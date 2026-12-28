using Microsoft.EntityFrameworkCore;

namespace Sales.Api.Data;

public enum OrderStatus
{
    Pending = 0,
    Completed = 1,
    Failed = 2
}

/// <summary>One sale of a stock vehicle. The vehicle and customer live in the Agency service, the payment in Payment.</summary>
public class Order
{
    public int Id { get; set; }
    public Guid AgencyId { get; set; }
    public int ImportedVehicleId { get; set; }
    public int CustomerId { get; set; }
    public decimal Amount { get; set; }
    public OrderStatus Status { get; set; }
    public int? PaymentId { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class SalesDbContext : DbContext
{
    public SalesDbContext(DbContextOptions<SalesDbContext> options) : base(options)
    {
    }

    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>(entity =>
        {
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.FailureReason).HasMaxLength(1000);
            entity.HasIndex(e => e.AgencyId);
        });
    }
}
