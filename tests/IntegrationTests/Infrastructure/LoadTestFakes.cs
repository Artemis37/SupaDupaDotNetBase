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

/// <summary>Answers 401 like a running API, or refuses the connection for the silent ones.</summary>
public sealed class SilentApiHandler(FakeStacks stacks) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        stacks.Silent.Contains(request.RequestUri!.Host.Split('.')[0])
            ? throw new HttpRequestException("Connection refused (simulated)")
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
}
