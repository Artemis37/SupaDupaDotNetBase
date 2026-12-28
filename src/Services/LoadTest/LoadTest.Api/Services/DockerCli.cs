using System.Diagnostics;

namespace LoadTest.Api.Services;

public sealed class DockerException(string message) : Exception(message);

public sealed record DockerResult(int ExitCode, string Output, string Errors)
{
    public string LastErrorLine => Errors.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "no message";
}

/// <summary>Runs the docker command. The only code that touches Docker.</summary>
// @ADR-admin-load-test-002 — the CLI over the mounted socket, because Compose is only available as a CLI.
public sealed class DockerCli
{
    public async Task<DockerResult> RunAsync(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? variables = null)
    {
        // A list of arguments, never a shell string, so no value can turn into another command.
        var start = new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true };

        // @ADR-admin-load-test-003 — Compose lets the caller's variables win over .env, so LoadTest's own settings
        // (ASPNETCORE_ENVIRONMENT and so on) must not reach it.
        start.Environment.Clear();
        foreach (var name in new[] { "PATH", "HOME" })
        {
            start.Environment[name] = Environment.GetEnvironmentVariable(name);
        }
        foreach (var (name, value) in variables ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return new DockerResult(process.ExitCode, await output, await errors);
    }

    /// <summary>Like <see cref="RunAsync"/>, but a failed command throws with Docker's own message.</summary>
    public async Task<string> RunOrThrowAsync(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? variables = null)
    {
        var result = await RunAsync(arguments, variables);
        return result.ExitCode == 0 ? result.Output : throw new DockerException($"Docker: {result.LastErrorLine}");
    }
}
