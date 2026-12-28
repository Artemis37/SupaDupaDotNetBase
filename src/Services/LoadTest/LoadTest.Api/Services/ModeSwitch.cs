using Microsoft.Extensions.Options;
using Shared.Application.Exceptions;

namespace LoadTest.Api.Services;

/// <summary>Turns load-test mode on and off and changes hardware limits.</summary>
public sealed class ModeSwitch
{
    private const int MinDatabaseMemoryMb = 2048;
    // Docker refuses less.
    private const int MinMemoryMb = 6;

    private readonly IStacks _stacks;
    private readonly ApiProbe _probe;
    private readonly LoadTestStore _store;
    private readonly ControlLock _lock;
    private readonly LoadTestOptions _options;
    private readonly ILogger<ModeSwitch> _logger;

    private volatile bool _changing;
    private volatile string? _problem;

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
        var stacks = await _stacks.ReadAsync();
        var (state, problem) = Judge(stacks);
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

    private (ModeState, string?) Judge(StacksState stacks)
    {
        if (_changing)
        {
            return (ModeState.Changing, null);
        }
        if (_problem is { } problem)
        {
            return (ModeState.Incomplete, problem);
        }

        var apis = stacks.Services.Where(s => !s.Service.IsDatabase).ToList();
        if (apis.All(s => !s.InLoadTestMode))
        {
            return (ModeState.Off, null);
        }

        // @BR-admin-load-test-002 — one API that isn't running or was left behind means the mode doesn't count as on.
        var missing = apis.Where(s => !s.Running || !s.InLoadTestMode).Select(s => s.Service.DisplayName).ToList();
        return missing.Count == 0
            ? (ModeState.On, null)
            : (ModeState.Incomplete, $"Not running in load-test mode: {string.Join(", ", missing)}.");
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
        if (limit.Cpus is not > 0 || limit.Cpus > mode.MaxCpus)
        {
            throw new RequestValidationException(FormattableString.Invariant(
                $"{service.DisplayName}: CPUs must be more than 0 and at most {mode.MaxCpus}."));
        }

        // @BR-admin-load-test-007
        var minimum = service.IsDatabase ? MinDatabaseMemoryMb : MinMemoryMb;
        if (limit.MemoryMb is not { } memory || memory < minimum || memory > mode.MaxMemoryMb)
        {
            throw new RequestValidationException($"{service.DisplayName}: memory must be from {minimum} to {mode.MaxMemoryMb} MB.");
        }
    }

    private static string DescribeSilent(IReadOnlyList<StackService> silent) =>
        $"No answer after the restart from {string.Join(", ", silent.Select(s => s.DisplayName))}.";

    private void StartChange(bool enabled, IReadOnlyList<HardwareLimit> limits)
    {
        _changing = true;
        _problem = null;
        // Takes up to a few minutes, so nobody waits for it.
        _ = Task.Run(async () =>
        {
            try
            {
                _logger.LogInformation("Changing the stacks: load-test mode {Enabled}, limits {Limits}", enabled, limits);
                await _stacks.ApplyAsync(enabled, limits);
                var silent = await _probe.FindSilentAsync(StackService.Apis, _options.AnswerWait);
                _problem = silent.Count == 0 ? null : DescribeSilent(silent);
            }
            catch (DockerException ex)
            {
                // Docker's message often doesn't say which service is down.
                _logger.LogError(ex, "Changing the stacks failed");
                var silent = await _probe.FindSilentAsync(StackService.Apis, TimeSpan.Zero);
                _problem = silent.Count == 0 ? ex.Message : $"{DescribeSilent(silent)} {ex.Message}";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Changing the stacks failed");
                _problem = "The change failed. See the log of the LoadTest service.";
            }
            finally
            {
                _changing = false;
            }
        });
    }
}
