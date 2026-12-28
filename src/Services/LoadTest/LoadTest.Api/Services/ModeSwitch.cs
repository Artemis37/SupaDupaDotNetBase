using Microsoft.Extensions.Options;
using Shared.Application.Exceptions;

namespace LoadTest.Api.Services;

/// <summary>Turns load-test mode on and off and changes hardware limits.</summary>
public sealed class ModeSwitch
{
    private const int MinDatabaseMemoryMb = 2048;
    // Docker refuses less.
    private const int MinMemoryMb = 6;
    private const double MinCpus = 0.01;

    private readonly IStacks _stacks;
    private readonly ApiProbe _probe;
    private readonly LoadTestStore _store;
    private readonly ControlLock _lock;
    private readonly LoadTestOptions _options;
    private readonly ILogger<ModeSwitch> _logger;

    private volatile bool _changing;

    /// <summary>What Docker said when the last change failed.</summary>
    private volatile string? _dockerProblem;

    /// <summary>The APIs that haven't answered yet since the last restart, or since LoadTest itself started.</summary>
    private IReadOnlyList<StackService> _unconfirmed = StackService.Apis;

    public ModeSwitch(IStacks stacks, ApiProbe probe, LoadTestStore store, ControlLock controlLock, IOptions<LoadTestOptions> options, ILogger<ModeSwitch> logger)
    {
        _stacks = stacks;
        _probe = probe;
        _store = store;
        _lock = controlLock;
        _options = options.Value;
        _logger = logger;
    }

    // @BR-admin-load-test-003, @ADR-admin-load-test-006 — read from the containers each time, so it stays on until
    // someone turns it off, and is right after a restart or a manual `docker compose`.
    public async Task<LoadTestMode> GetAsync()
    {
        // Read first: what follows may see the containers halfway through a change.
        var changing = _changing;
        var stacks = await _stacks.ReadAsync();
        var (state, problem) = changing ? (ModeState.Changing, null) : Judge(stacks, await FindUnconfirmedAsync());
        return new LoadTestMode(state, problem, stacks.MaxCpus, stacks.MaxMemoryMb,
            stacks.Services.Select(s => new HardwareLimit(s.Service.Name, s.Cpus, s.MemoryMb)).ToList());
    }

    /// <summary>Starts the change and returns. <see cref="GetAsync"/> tells when it is done.</summary>
    // @BR-admin-load-test-002
    // @BR-admin-load-test-008, @BR-admin-load-test-009 — no limits are passed on, so every service gets its default.
    public Task SetEnabledAsync(bool enabled) => _lock.RunAsync(() =>
    {
        ThrowIfBusy();
        StartChange(enabled, []);
        return Task.FromResult(true);
    });

    // @BR-admin-load-test-005
    public Task SetLimitsAsync(IReadOnlyList<HardwareLimit> changes) => _lock.RunAsync(async () =>
    {
        ThrowIfBusy();
        var mode = await GetAsync();
        if (mode.State == ModeState.Off)
        {
            throw new BusinessLogicException("Turn load-test mode on first. Limits can only change while it is on.");
        }

        foreach (var change in changes)
        {
            Validate(change, mode);
        }

        // Limits that weren't sent keep their current value.
        StartChange(true, mode.Limits.Select(current => changes.FirstOrDefault(c => c.Name == current.Name) ?? current).ToList());
        return true;
    });

    // @BR-admin-load-test-002 — asked again until each API has answered once, so a slow start isn't held against it forever.
    private async Task<IReadOnlyList<StackService>> FindUnconfirmedAsync()
    {
        var before = Volatile.Read(ref _unconfirmed);
        // During a load test a slow answer says nothing about the mode.
        if (before.Count == 0 || _store.Active != null)
        {
            return [];
        }

        var silent = await _probe.FindSilentAsync(before, TimeSpan.Zero);
        // Unless a new change has started meanwhile.
        Interlocked.CompareExchange(ref _unconfirmed, silent, before);
        return silent;
    }

    private (ModeState, string?) Judge(StacksState stacks, IReadOnlyList<StackService> silent)
    {
        // @BR-admin-load-test-002 — one API or database that isn't running or was left behind means the mode doesn't count as on.
        var off = stacks.Services.All(s => !s.InLoadTestMode);
        var missing = off
            ? []
            : stacks.Services.Where(s => !s.Running || (!s.InLoadTestMode && !s.Service.IsDatabase)).Select(s => s.Service).ToList();
        var problems = new List<string>();
        if (missing.Count > 0)
        {
            problems.Add($"Not running in load-test mode: {Names(missing)}.");
        }
        if (silent.Except(missing).ToList() is { Count: > 0 } running)
        {
            problems.Add($"No answer after the restart from {Names(running)}.");
        }
        if (_dockerProblem is { } dockerProblem)
        {
            problems.Add(dockerProblem);
        }

        // Off is off, also when something went wrong on the way.
        return (off ? ModeState.Off : problems.Count == 0 ? ModeState.On : ModeState.Incomplete,
            problems.Count == 0 ? null : string.Join(" ", problems));
    }

    // @BR-admin-load-test-010
    private void ThrowIfBusy()
    {
        if (_store.Active != null)
        {
            throw new BusinessLogicException("A load test is running. Stop it or wait until it ends.");
        }
        if (_changing)
        {
            throw new BusinessLogicException("Load-test mode is already changing. Wait until it is done.");
        }
    }

    private static void Validate(HardwareLimit limit, LoadTestMode mode)
    {
        var service = StackService.All.FirstOrDefault(s => s.Name == limit.Name)
            ?? throw new RequestValidationException($"Unknown service '{limit.Name}'.");

        // @BR-admin-load-test-006
        if (limit.Cpus is not >= MinCpus || limit.Cpus > mode.MaxCpus)
        {
            throw new RequestValidationException(FormattableString.Invariant(
                $"{service.DisplayName}: CPUs must be from {MinCpus} to {mode.MaxCpus}."));
        }

        // @BR-admin-load-test-007
        var minimum = service.IsDatabase ? MinDatabaseMemoryMb : MinMemoryMb;
        if (limit.MemoryMb is not { } memory || memory < minimum || memory > mode.MaxMemoryMb)
        {
            throw new RequestValidationException($"{service.DisplayName}: memory must be from {minimum} to {mode.MaxMemoryMb} MB.");
        }
    }

    private static string Names(IEnumerable<StackService> services) => string.Join(", ", services.Select(s => s.DisplayName));

    private void StartChange(bool enabled, IReadOnlyList<HardwareLimit> limits)
    {
        _changing = true;
        _dockerProblem = null;
        Volatile.Write(ref _unconfirmed, StackService.Apis);
        // Takes up to a few minutes, so nobody waits for it.
        _ = Task.Run(async () =>
        {
            try
            {
                _logger.LogInformation("Changing the stacks: load-test mode {Enabled}, limits {Limits}", enabled, limits);
                await _stacks.ApplyAsync(enabled, limits);
                Volatile.Write(ref _unconfirmed, await _probe.FindSilentAsync(StackService.Apis, _options.AnswerWait));
            }
            catch (DockerException ex)
            {
                _logger.LogError(ex, "Changing the stacks failed");
                _dockerProblem = ex.Message;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Changing the stacks failed");
                _dockerProblem = "The change failed. See the log of the LoadTest service.";
            }
            finally
            {
                _changing = false;
            }
        });
    }
}
