using System.Collections.Concurrent;
using System.Net;
using LoadTest.Api.Services;

namespace IntegrationTests.Infrastructure;

/// <summary>Both Docker stacks, in memory. The computer has 8 CPUs and 8,000 MB.</summary>
public sealed class FakeStacks : IStacks
{
    private static readonly Dictionary<string, HardwareLimit> LoadTestDefaults = new()
    {
        ["identity"] = new("identity", 0.5, 256),
        ["manufacturer"] = new("manufacturer", 1, 512),
        ["sql-manufacturer"] = new("sql-manufacturer", 2, 2048),
        ["agency"] = new("agency", 1, 512),
        ["sync"] = new("sync", 0.5, 256),
        ["sales"] = new("sales", 0.5, 256),
        ["payment"] = new("payment", 0.5, 256),
        ["sql-agency"] = new("sql-agency", 2, 2048)
    };

    private volatile StacksState _state = Create(loadTestMode: false, []);

    /// <summary>Names of APIs that don't answer.</summary>
    public ConcurrentBag<string> Silent { get; private set; } = [];

    /// <summary>While set, a change waits for it.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public string? FailWith { get; set; }

    /// <summary>Stops one container, as `docker stop` would.</summary>
    public void Stop(string name) => _state = _state with
    {
        Services = _state.Services.Select(s => s.Service.Name == name ? s with { Running = false } : s).ToList()
    };

    public int Changes { get; private set; }

    public void SilentIs(params string[] names) => Silent = [.. names];

    public Task<StacksState> ReadAsync() => Task.FromResult(_state);

    public async Task ApplyAsync(bool loadTestMode, IReadOnlyList<HardwareLimit> limits)
    {
        Changes++;
        if (Hold is { } hold)
        {
            await hold.Task;
        }
        if (FailWith is { } message)
        {
            throw new DockerException(message);
        }
        _state = Create(loadTestMode, limits);
    }

    private static StacksState Create(bool loadTestMode, IReadOnlyList<HardwareLimit> limits) => new(8, 8_000, StackService.All.Select(service =>
    {
        var limit = limits.FirstOrDefault(l => l.Name == service.Name) ?? LoadTestDefaults[service.Name];
        // Outside load-test mode only the database servers have a limit.
        return loadTestMode || service.IsDatabase
            ? new ServiceState(service, true, loadTestMode && !service.IsDatabase, limit.Cpus, limit.MemoryMb)
            : new ServiceState(service, true, false, null, null);
    }).ToList());
}

/// <summary>A load generator that does what the test tells it to.</summary>
public sealed class FakeLoadGenerator : ILoadGenerator
{
    public volatile GeneratorState? State;
    public volatile LoadTestRecord? Started;
    public string? FailStartWith { get; set; }
    public int Starts;

    public Task StartAsync(LoadTestRecord test)
    {
        Interlocked.Increment(ref Starts);
        if (FailStartWith is { } message)
        {
            throw new DockerException(message);
        }
        Started = test;
        State = new GeneratorState(true);
        return Task.CompletedTask;
    }

    public Task<GeneratorState?> ReadAsync(LoadTestRecord test) => Task.FromResult(State);

    /// <summary>Goes on after a stop request, until it is stopped by force.</summary>
    public bool IgnoresStop { get; set; }

    public int ForcedStops;

    public Task StopAsync()
    {
        if (!IgnoresStop)
        {
            End(103);
        }
        return Task.CompletedTask;
    }

    public Task ForceStopAsync()
    {
        Interlocked.Increment(ref ForcedStops);
        End(137);
        return Task.CompletedTask;
    }

    public Task RemoveAsync() => Task.CompletedTask;

    public void Report(long sent, long failed = 0, long droppedIterations = 0) =>
        State = new GeneratorState(true, new LiveNumbers(sent, failed, droppedIterations));

    public void End(int exitCode, GeneratorResult? result = null, string? problem = null, DateTime? endedAt = null) =>
        State = new GeneratorState(false, ExitCode: exitCode, Result: result, Problem: problem, EndedAt: endedAt);
}

/// <summary>Answers 401 like a running API, or refuses the connection for the silent ones.</summary>
public sealed class SilentApiHandler(FakeStacks stacks) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        stacks.Silent.Contains(request.RequestUri!.Host.Split('.')[0])
            ? throw new HttpRequestException("Connection refused (simulated)")
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
}
