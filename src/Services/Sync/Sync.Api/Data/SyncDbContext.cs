using Microsoft.EntityFrameworkCore;

namespace Sync.Api.Data;

public enum VehicleStatus
{
    Available = 0,
    Sold = 1
}

public enum SyncTrigger
{
    Manual = 0,
    Schedule = 1
}

public enum SyncRunStatus
{
    Running = 0,
    Succeeded = 1,
    Failed = 2,
    Stopped = 3
}

/// <summary>Copy of a Manufacturer vehicle, with the same id. Property names match the vehicle feed.</summary>
public class SyncedVehicle
{
    public int Id { get; set; }
    public Guid ManufacturerId { get; set; }
    public string ManufacturerName { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public int VariantId { get; set; }
    public string VariantName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Vin { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public VehicleStatus Status { get; set; }
    public DateTime SyncedAt { get; set; }
}

public class SyncRun
{
    public int Id { get; set; }
    public SyncTrigger Trigger { get; set; }
    public SyncRunStatus Status { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int VehiclesRead { get; set; }
    public string? Error { get; set; }
}

public class SyncDbContext : DbContext
{
    public SyncDbContext(DbContextOptions<SyncDbContext> options) : base(options)
    {
    }

    public DbSet<SyncedVehicle> SyncedVehicles => Set<SyncedVehicle>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SyncedVehicle>(entity =>
        {
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.ManufacturerName).HasMaxLength(200);
            entity.Property(e => e.ModelName).HasMaxLength(100);
            entity.Property(e => e.VariantName).HasMaxLength(100);
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.Property(e => e.Vin).HasMaxLength(17);
            entity.Property(e => e.Color).HasMaxLength(50);
        });

        modelBuilder.Entity<SyncRun>().Property(e => e.Error).HasMaxLength(1000);
    }
}
