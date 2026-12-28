namespace LoadTest.Api.Services;

public enum ModeState { Off, Changing, On, Incomplete }

public enum LoadTestStatus { Preparing, Running, Completed, Stopped, Failed }

public enum SyncRan { Unknown, No, Yes }

/// <summary>The most CPU and memory one service may use. Null means no limit.</summary>
public sealed record HardwareLimit(string Name, double? Cpus, int? MemoryMb);

public sealed record LoadTestMode(ModeState State, string? Problem, double MaxCpus, int MaxMemoryMb, IReadOnlyList<HardwareLimit> Limits);

/// <summary>Null when no request of this kind succeeded.</summary>
public sealed record ResponseTime(string Kind, double? P95Ms, double? P99Ms);

/// <summary>One load test, running or finished.</summary>
public sealed record LoadTestRecord
{
    public int Id { get; init; }
    public LoadTestStatus Status { get; init; }
    /// <summary>Why it failed.</summary>
    public string? Reason { get; init; }
    public DateTime? StopRequestedAt { get; init; }
    public bool StopRequested => StopRequestedAt != null;

    public int TargetRate { get; init; }
    public int DurationMinutes { get; init; }
    public IReadOnlyList<HardwareLimit> Limits { get; init; } = [];

    public DateTime StartedAt { get; init; }
    /// <summary>When the first request was seen, after the test accounts were created.</summary>
    public DateTime? RunningSince { get; init; }
    public DateTime? EndedAt { get; init; }
    public double ElapsedSeconds { get; init; }

    public long Sent { get; init; }
    public long Failed { get; init; }
    public long Dropped { get; init; }
    /// <summary>Requests per second: over the last 5 seconds while running, over the whole test afterwards.</summary>
    public double ReachedRate { get; init; }
    public IReadOnlyList<ResponseTime> ResponseTimes { get; init; } = [];
    public SyncRan SyncRan { get; init; }

    public bool IsActive => Status is LoadTestStatus.Preparing or LoadTestStatus.Running;
}
