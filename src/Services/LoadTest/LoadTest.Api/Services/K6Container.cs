using System.Text.Json;
using Microsoft.Extensions.Options;
using Shared.Web.Extensions;

namespace LoadTest.Api.Services;

public sealed record LiveNumbers(long Sent, long Failed, long DroppedIterations);

public sealed record GeneratorResult(long Sent, long Failed, long DroppedIterations, IReadOnlyList<ResponseTime> ResponseTimes);

/// <summary>
/// The load generator of one test. While it runs, <see cref="Live"/> is null until the first request was sent.
/// Once it ended, <see cref="ExitCode"/> says how, and <see cref="Result"/> is null if it couldn't write one.
/// </summary>
public sealed record GeneratorState(bool Running, LiveNumbers? Live = null, int ExitCode = 0, GeneratorResult? Result = null, string? Problem = null, DateTime? EndedAt = null);

public interface ILoadGenerator
{
    /// <summary>Throws <see cref="DockerException"/> when it can't start.</summary>
    Task StartAsync(LoadTestRecord test);

    /// <summary>Null when this test has no load generator.</summary>
    Task<GeneratorState?> ReadAsync(LoadTestRecord test);

    /// <summary>Asks it to stop and write its result. It may take a moment, or ignore it.</summary>
    Task StopAsync();

    Task ForceStopAsync();

    /// <summary>Removes a load generator that has ended.</summary>
    Task RemoveAsync();
}

/// <summary>Runs k6 in its own container.</summary>
public sealed class K6Container : ILoadGenerator
{
    private const string Image = "grafana/k6:2.4.0";
    private const string Name = "supadupa-load-generator";
    private const string Label = "supadupa.load-test";

    private readonly DockerCli _docker;
    private readonly HttpClient _k6;
    private readonly string _scripts;

    public K6Container(DockerCli docker, IHttpClientFactory httpClientFactory, IOptions<LoadTestOptions> options)
    {
        _docker = docker;
        _scripts = options.Value.ScriptsPath;
        _k6 = httpClientFactory.CreateClient();
        _k6.BaseAddress = new Uri($"http://{Name}:6565/");
        _k6.Timeout = TimeSpan.FromSeconds(3);
    }

    public async Task StartAsync(LoadTestRecord test)
    {
        // Without force: clears a leftover that ended, and leaves a running one alone, so the name stays taken.
        await RemoveAsync();

        // @ADR-admin-load-test-004 — its own container with 1 CPU. Docker refuses a second one with the same name.
        // @ADR-admin-load-test-008 — the unchanged image; the scripts are copied in.
        List<string> arguments =
        [
            "create", "--pull", "never", "--name", Name, "--label", $"{Label}={test.Id}",
            "--cpus", "1", "--memory", "1g",
            // k6 logs every failed request: cap the log.
            "--log-driver", "json-file", "--log-opt", "max-size=10m", "--log-opt", "max-file=2",
            "--network", "supadupa-loadtest_default"
        ];
        // @ADR-admin-load-test-005 — inside the stacks' networks, so requests skip Docker Desktop's port forwarding.
        foreach (var stack in StackService.Stacks)
        {
            arguments.AddRange(["--network", $"supadupa-{stack}_default"]);
        }
        foreach (var service in StackService.UnderTest)
        {
            arguments.AddRange(["-e", $"{service.Variable}_URL={service.InternalUrl}"]);
        }
        arguments.AddRange(["-e", $"RATE={test.TargetRate}", "-e", $"DURATION={test.DurationMinutes}m"]);
        arguments.AddRange([Image, "run", "--quiet", "--address", "0.0.0.0:6565", "/scripts/load-test.js"]);

        await _docker.RunOrThrowAsync(arguments);
        try
        {
            await _docker.RunOrThrowAsync(["cp", $"{_scripts}/.", $"{Name}:/scripts"]);
            await _docker.RunOrThrowAsync(["start", Name]);
        }
        catch (DockerException)
        {
            await RemoveAsync();
            throw;
        }
    }

    public async Task<GeneratorState?> ReadAsync(LoadTestRecord test)
    {
        var inspect = await _docker.RunAsync(["container", "inspect", Name]);
        if (inspect.ExitCode != 0)
        {
            return inspect.Errors.Contains("no such container", StringComparison.OrdinalIgnoreCase)
                ? null
                : throw new DockerException($"Docker: {inspect.LastErrorLine}");
        }

        using var json = JsonDocument.Parse(inspect.Output);
        var container = json.RootElement[0];
        var state = container.GetProperty("State");
        var labels = container.GetProperty("Config").GetProperty("Labels");
        if (!labels.TryGetProperty(Label, out var id) || id.GetString() != test.Id.ToString() || state.GetProperty("Status").GetString() == "created")
        {
            return null;
        }
        if (state.GetProperty("Running").GetBoolean())
        {
            return new GeneratorState(true, await ReadLiveAsync());
        }

        var logs = await _docker.RunAsync(["logs", "--tail", "50", Name]);
        var lastErrors = logs.Errors.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3);
        var exitCode = state.GetProperty("ExitCode").GetInt32();
        return new GeneratorState(
            false,
            ExitCode: exitCode,
            Result: ParseResult(logs.Output),
            // The log may only show failed requests, so the code always comes first.
            Problem: state.GetProperty("OOMKilled").GetBoolean()
                ? "The load generator ran out of memory."
                : $"The load generator stopped with code {exitCode}. {string.Join(" ", lastErrors)}".TrimEnd(),
            EndedAt: state.GetProperty("FinishedAt").GetDateTime());
    }

    public async Task StopAsync()
    {
        try
        {
            using var response = await _k6.PatchAsJsonAsync("v1/status", new { data = new { type = "status", id = "default", attributes = new { stopped = true } } });
            response.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException)
        {
            await ForceStopAsync();
        }
        catch (TaskCanceledException)
        {
            // Busy: it may have accepted the stop. If not, the monitor stops it by force a few seconds later.
        }
    }

    public Task ForceStopAsync() => _docker.RunAsync(["kill", Name]);

    public Task RemoveAsync() => _docker.RunAsync(["rm", Name]);

    private async Task<LiveNumbers?> ReadLiveAsync()
    {
        try
        {
            return ParseLive(await _k6.GetStringAsync("v1/metrics"));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>Reads k6's answer to GET /v1/metrics.</summary>
    public static LiveNumbers? ParseLive(string metricsJson)
    {
        using var json = JsonDocument.Parse(metricsJson);
        var samples = json.RootElement.GetProperty("data").EnumerateArray()
            .ToDictionary(m => m.GetProperty("id").GetString()!, m => m.GetProperty("attributes").GetProperty("sample"));
        double Value(string metric, string field) =>
            samples.TryGetValue(metric, out var sample) && sample.TryGetProperty(field, out var value) ? value.GetDouble() : 0;

        // {scenario:stress} leaves out the requests that create the accounts.
        var sent = (long)Value("http_reqs{scenario:stress}", "count");
        return sent == 0
            ? null
            : new LiveNumbers(sent, (long)Math.Round(Value("http_req_failed{scenario:stress}", "rate") * sent), (long)Value("dropped_iterations", "count"));
    }

    /// <summary>Finds the line of JSON that load-test.js writes at the end.</summary>
    public static GeneratorResult? ParseResult(string output)
    {
        var line = output.Split('\n', StringSplitOptions.TrimEntries).LastOrDefault(l => l.StartsWith("{\"sent\"", StringComparison.Ordinal));
        return line == null ? null : JsonSerializer.Deserialize<GeneratorResult>(line, ServiceDefaultsExtensions.JsonOptions);
    }
}
