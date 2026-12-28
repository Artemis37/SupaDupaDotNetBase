using System.ComponentModel.DataAnnotations;

namespace Sync.Api.Services;

public class SyncOptions
{
    public const string SectionName = "Sync";

    /// <summary>Whether the scheduled job is on when the service starts. An admin can switch it afterwards.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Pause between scheduled syncs.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00", ErrorMessage = "Sync:Interval must be between 1 second and 1 day")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Vehicles per call to the Manufacturer service.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 500;
}
