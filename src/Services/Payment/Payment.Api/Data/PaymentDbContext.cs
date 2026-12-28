using Microsoft.EntityFrameworkCore;

namespace Payment.Api.Data;

public enum PaymentStatus
{
    Charged = 0,
    Declined = 1
}

/// <summary>One charge attempt for an order of the Sales service.</summary>
public class OrderPayment
{
    public int Id { get; set; }
    public Guid AgencyId { get; set; }
    public int OrderId { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PaymentDbContext : DbContext
{
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options)
    {
    }

    public DbSet<OrderPayment> Payments => Set<OrderPayment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrderPayment>(entity =>
        {
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.HasIndex(e => e.AgencyId);
        });
    }
}
