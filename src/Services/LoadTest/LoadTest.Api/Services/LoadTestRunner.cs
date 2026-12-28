using Microsoft.Extensions.Options;
using Shared.Application.Exceptions;

namespace LoadTest.Api.Services;

/// <summary>Starts, follows and stops load tests.</summary>
public sealed class LoadTestRunner
{
    /// <summary>
    /// k6 counts dropped iterations, not requests. REQUESTS_PER_ITERATION in stress.js, at its default WRITE_RATIO.
    /// </summary>
    private const double RequestsPerIteration = 1.24;

    private static readonly TimeSpan RateWindow = TimeSpan.FromSeconds(5);

    /// <summary>On top of its duration: up to 2 minutes to create accounts, 30 seconds for the last answers, and some room.</summary>
    private static readonly TimeSpan ExtraTime = TimeSpan.FromMinutes(4);

    private readonly ModeSwitch _mode;
    private readonly ApiProbe _probe;
    private readonly ILoadGenerator _generator;
    private readonly LoadTestStore _store;
    private readonly ControlLock _lock;
    private readonly SyncCheck _syncCheck;
    private readonly TimeSpan _stopWait;
    private readonly ILogger<LoadTestRunner> _logger;

    // Recent (time, sent) pairs of the running test, for the live rate.
    private readonly Queue<(DateTime At, long Sent)> _samples = new();

    public LoadTestRunner(
        ModeSwitch mode, ApiProbe probe, ILoadGenerator generator, LoadTestStore store, ControlLock controlLock, SyncCheck syncCheck, IOptions<LoadTestOptions> options, ILogger<LoadTestRunner> logger)
    {
        _mode = mode;
        _probe = probe;
        _generator = generator;
        _store = store;
        _lock = controlLock;
        _syncCheck = syncCheck;
        _stopWait = options.Value.StopWait;
        _logger = logger;
    }

    public Task<LoadTestRecord> StartAsync(int targetRate, int durationMinutes) => _lock.RunAsync(async () =>
    {
        // @BR-admin-load-test-015 — decided under the lock, so two starts at the same moment can't both pass.
        if (_store.Active != null)
        {
            throw new BusinessLogicException("A load test is already running.");
        }

        // @BR-admin-load-test-011
        var mode = await _mode.GetAsync();
        if (mode.State != ModeState.On)
        {
            throw new BusinessLogicException(mode.State switch
            {
                ModeState.Off => "Load-test mode is off. Turn it on first.",
                ModeState.Changing => "Load-test mode is still changing. Wait until it is on.",
                _ => $"Load-test mode is incomplete. {mode.Problem}"
            });
        }

        // @BR-admin-load-test-012
        var silent = await _probe.FindSilentAsync(StackService.UnderTest, TimeSpan.Zero);
        if (silent.Count > 0)
        {
            throw new BusinessLogicException($"No answer from {string.Join(", ", silent.Select(s => s.DisplayName))}.");
        }

        _samples.Clear();
        var test = _store.Add(new LoadTestRecord
        {
            Status = LoadTestStatus.Preparing,
            TargetRate = targetRate,
            DurationMinutes = durationMinutes,
            // @BR-admin-load-test-024 — a copy, so a later change of the limits doesn't change this result.
            Limits = mode.Limits,
            StartedAt = DateTime.UtcNow
        });
        _logger.LogInformation("Load test {Id} starts: {Rate} requests/s for {Minutes} min", test.Id, targetRate, durationMinutes);

        try
        {
            await _generator.StartAsync(test);
        }
        catch (DockerException ex)
        {
            test = await FinishAsync(test, LoadTestStatus.Failed, ex.Message, null);
        }
        return test;
    });

    // @BR-admin-load-test-018
    public Task<LoadTestRecord> StopAsync(int id) => _lock.RunAsync(async () =>
    {
        var test = _store.All.FirstOrDefault(t => t.Id == id) ?? throw new KeyNotFoundException();
        if (test.IsActive)
        {
            test = test with { StopRequestedAt = test.StopRequestedAt ?? DateTime.UtcNow };
            // Before saving, so a full disk can't prevent the stop.
            await _generator.StopAsync();
            _store.Update(test);
        }
        // Already ended by itself: it stays what it is.
        return test;
    });

    /// <summary>Called every few seconds, whether or not anyone is looking.</summary>
    // @BR-admin-load-test-019 — nothing here depends on a page or a login.
    public Task MonitorAsync() => _lock.RunAsync(async () =>
    {
        if (_store.Active is not { } test)
        {
            return false;
        }

        var generator = await _generator.ReadAsync(test);
        if (generator == null)
        {
            // @BR-admin-load-test-023 — for example after the computer restarted.
            await FinishAsync(test, LoadTestStatus.Failed, "The load generator is gone.", null, (test.RunningSince ?? test.StartedAt).AddSeconds(test.ElapsedSeconds));
        }
        else if (generator.Running)
        {
            // Tried again at every check until it works.
            if (IsOverdue(test, DateTime.UtcNow) || DateTime.UtcNow - test.StopRequestedAt > _stopWait)
            {
                _logger.LogWarning("Load test {Id}: stopping the load generator by force", test.Id);
                await _generator.ForceStopAsync();
            }
            // @BR-admin-load-test-020 — failed requests are only counted. They never end the test.
            if (generator.Live is { } live)
            {
                _store.Update(WithLiveNumbers(test, live));
            }
        }
        else
        {
            var (status, reason) = Judge(test, generator);
            await FinishAsync(test, status, reason, generator.Result, generator.EndedAt);
        }
        return true;
    });

    private static bool IsOverdue(LoadTestRecord test, DateTime at) => at - test.StartedAt > TimeSpan.FromMinutes(test.DurationMinutes) + ExtraTime;

    private static (LoadTestStatus, string?) Judge(LoadTestRecord test, GeneratorState generator) => generator.ExitCode switch
    {
        // @BR-admin-load-test-022 — 99 only means that a target such as "p95 under 1 s" was missed.
        0 or 99 => (LoadTestStatus.Completed, null),
        103 => (LoadTestStatus.Stopped, null),
        _ when test.StopRequested => (LoadTestStatus.Stopped, null),
        // @BR-admin-load-test-023
        _ when IsOverdue(test, generator.EndedAt ?? DateTime.UtcNow) => (LoadTestStatus.Failed, "The load generator did not end in time."),
        _ => (LoadTestStatus.Failed, string.IsNullOrWhiteSpace(generator.Problem) ? $"The load generator stopped with code {generator.ExitCode}." : generator.Problem)
    };

    private LoadTestRecord WithLiveNumbers(LoadTestRecord test, LiveNumbers live)
    {
        var now = DateTime.UtcNow;
        var since = test.RunningSince ?? now;

        _samples.Enqueue((now, live.Sent));
        while (_samples.Count > 2 && now - _samples.Peek().At > RateWindow)
        {
            _samples.Dequeue();
        }
        var (oldestAt, oldestSent) = _samples.Peek();
        var seconds = (now - oldestAt).TotalSeconds;

        return test with
        {
            Status = LoadTestStatus.Running,
            RunningSince = since,
            ElapsedSeconds = Math.Min((now - since).TotalSeconds, test.DurationMinutes * 60),
            Sent = live.Sent,
            Failed = live.Failed,
            Dropped = ToRequests(live.DroppedIterations),
            ReachedRate = seconds > 0 ? (live.Sent - oldestSent) / seconds : 0
        };
    }

    private async Task<LoadTestRecord> FinishAsync(LoadTestRecord test, LoadTestStatus status, string? reason, GeneratorResult? result, DateTime? endedAt = null)
    {
        // Not always now: LoadTest itself may have been down when the test ended.
        var end = endedAt ?? DateTime.UtcNow;
        var elapsed = status switch
        {
            LoadTestStatus.Completed => test.DurationMinutes * 60,
            LoadTestStatus.Stopped when test.RunningSince is { } since => Math.Clamp((end - since).TotalSeconds, 0, test.DurationMinutes * 60),
            // It may have died long before this check, for example when the computer restarted.
            _ => test.ElapsedSeconds
        };

        test = test with { Status = status, Reason = reason, EndedAt = end, ElapsedSeconds = elapsed };
        if (result != null)
        {
            // @BR-admin-load-test-025 — two numbers, never added together.
            test = test with
            {
                Sent = result.Sent,
                Failed = result.Failed,
                Dropped = ToRequests(result.DroppedIterations),
                ResponseTimes = result.ResponseTimes
            };
        }
        // @BR-admin-load-test-021 — the sync schedule is left alone. The result only says whether a sync ran.
        test = test with { ReachedRate = elapsed > 0 ? test.Sent / elapsed : 0, SyncRan = await _syncCheck.RanBetweenAsync(test.StartedAt, end) };

        _store.Update(test);
        await _generator.RemoveAsync();
        _logger.LogInformation("Load test {Id} ended: {Status} {Reason}", test.Id, status, reason);
        return test;
    }

    private static long ToRequests(long iterations) => (long)Math.Round(iterations * RequestsPerIteration);
}
