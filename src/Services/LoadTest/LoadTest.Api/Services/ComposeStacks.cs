using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace LoadTest.Api.Services;

/// <summary>What Docker says about one service right now.</summary>
public sealed record ServiceState(StackService Service, bool Running, bool InLoadTestMode, double? Cpus, int? MemoryMb);

public sealed record StacksState(double MaxCpus, int MaxMemoryMb, IReadOnlyList<ServiceState> Services);

public interface IStacks
{
    Task<StacksState> ReadAsync();

    /// <summary>Restarts both stacks where needed. Limits that aren't given get their default. Throws <see cref="DockerException"/>.</summary>
    Task ApplyAsync(bool loadTestMode, IReadOnlyList<HardwareLimit> limits);
}

/// <summary>Reads and switches the two stacks with the same compose files a person would use.</summary>
public sealed class ComposeStacks : IStacks
{
    private readonly DockerCli _docker;
    private readonly string _folder;
    private (double Cpus, int MemoryMb)? _maximum;

    public ComposeStacks(DockerCli docker, IOptions<LoadTestOptions> options)
    {
        _docker = docker;
        _folder = options.Value.StacksPath;
    }

    public async Task<StacksState> ReadAsync()
    {
        var maximum = _maximum ??= await ReadMaximumAsync();

        // Exits with 1 when a container doesn't exist, but still prints the ones that do.
        var inspect = await _docker.RunAsync(["container", "inspect", .. StackService.All.Select(s => s.ContainerName)]);
        if (inspect.ExitCode != 0 && !inspect.Errors.Contains("no such container", StringComparison.OrdinalIgnoreCase))
        {
            throw new DockerException($"Docker: {inspect.LastErrorLine}");
        }
        using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(inspect.Output) ? "[]" : inspect.Output);
        var containers = json.RootElement.EnumerateArray().ToDictionary(c => c.GetProperty("Name").GetString()!.TrimStart('/'));

        var services = StackService.All
            .Select(s => containers.TryGetValue(s.ContainerName, out var container)
                ? Read(s, container)
                : new ServiceState(s, false, false, null, null))
            .ToList();
        return new StacksState(maximum.Cpus, maximum.MemoryMb, services);
    }

    public async Task ApplyAsync(bool loadTestMode, IReadOnlyList<HardwareLimit> limits)
    {
        foreach (var stack in StackService.Stacks)
        {
            List<string> arguments = ["compose", "-f", $"{_folder}/{stack}/docker-compose.yml"];
            if (loadTestMode)
            {
                // @BR-admin-load-test-004 — this file turns the request limit off.
                arguments.AddRange(["-f", $"{_folder}/{stack}/docker-compose.loadtest.yml"]);
            }
            arguments.AddRange(["up", "-d", "--no-build", "--wait", "--wait-timeout", "180"]);

            await _docker.RunOrThrowAsync(arguments, VariablesOf(stack, limits));
        }
    }

    /// <summary>The variables the compose files read their limits from, such as AGENCY_CPUS and AGENCY_MEMORY.</summary>
    public static Dictionary<string, string> VariablesOf(string stack, IReadOnlyList<HardwareLimit> limits)
    {
        var variables = new Dictionary<string, string>();
        foreach (var service in StackService.All.Where(s => s.Stack == stack))
        {
            var limit = limits.FirstOrDefault(l => l.Name == service.Name);
            if (limit?.Cpus is { } cpus)
            {
                variables[$"{service.Variable}_CPUS"] = cpus.ToString(CultureInfo.InvariantCulture);
            }
            if (limit?.MemoryMb is { } memory)
            {
                variables[$"{service.Variable}_MEMORY"] = $"{memory}M";
            }
        }
        return variables;
    }

    private static ServiceState Read(StackService service, JsonElement container)
    {
        var host = container.GetProperty("HostConfig");
        var cpus = host.GetProperty("NanoCpus").GetInt64();
        var memory = host.GetProperty("Memory").GetInt64();
        // Only this one variable is read. The others hold passwords and must not leave this method.
        var inLoadTestMode = container.GetProperty("Config").GetProperty("Env").EnumerateArray()
            .Any(e => string.Equals(e.GetString(), "RateLimiting__Enabled=false", StringComparison.OrdinalIgnoreCase));

        return new ServiceState(
            service,
            container.GetProperty("State").GetProperty("Status").GetString() == "running",
            inLoadTestMode,
            cpus == 0 ? null : cpus / 1e9,
            memory == 0 ? null : (int)(memory / 1024 / 1024));
    }

    private async Task<(double, int)> ReadMaximumAsync()
    {
        using var info = JsonDocument.Parse(await _docker.RunOrThrowAsync(["info", "--format", "{{json .}}"]));
        return (info.RootElement.GetProperty("NCPU").GetDouble(), (int)(info.RootElement.GetProperty("MemTotal").GetInt64() / 1024 / 1024));
    }
}
