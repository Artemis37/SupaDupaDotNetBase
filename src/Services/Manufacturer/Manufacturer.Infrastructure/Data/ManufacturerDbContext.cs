using Manufacturer.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Shared.Application.Security;
using Shared.Infrastructure.Data;

namespace Manufacturer.Infrastructure.Data;

public class ManufacturerDbContext : AuditableDbContext
{
    public ManufacturerDbContext(DbContextOptions<ManufacturerDbContext> options, ICurrentUser currentUser)
        : base(options, currentUser)
    {
    }

    public DbSet<ManufacturerProfile> Manufacturers => Set<ManufacturerProfile>();
    public DbSet<VehicleModel> VehicleModels => Set<VehicleModel>();
    public DbSet<VehicleVariant> VehicleVariants => Set<VehicleVariant>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<BuyRequest> BuyRequests => Set<BuyRequest>();
    public DbSet<BuyRequestItem> BuyRequestItems => Set<BuyRequestItem>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ManufacturerProfile>(entity =>
        {
            entity.ToTable("Manufacturers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Country).HasMaxLength(100);
        });

        modelBuilder.Entity<VehicleModel>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Type).IsRequired().HasConversion<int>();
            entity.HasIndex(e => new { e.ManufacturerId, e.Name });

            entity.HasOne(e => e.Manufacturer)
                .WithMany(m => m.Models)
                .HasForeignKey(e => e.ManufacturerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<VehicleVariant>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.HasIndex(e => e.ManufacturerId);

            entity.HasOne(e => e.Model)
                .WithMany(m => m.Variants)
                .HasForeignKey(e => e.ModelId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Vehicle>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Vin).IsRequired().HasMaxLength(17);
            entity.Property(e => e.Color).IsRequired().HasMaxLength(50);
            entity.Property(e => e.Status).IsRequired().HasConversion<int>();
            entity.Property(e => e.ConcurrencyStamp).IsConcurrencyToken();

            entity.HasIndex(e => e.Vin).IsUnique();
            entity.HasIndex(e => new { e.VariantId, e.Status });
            entity.HasIndex(e => e.ManufacturerId);

            entity.HasOne(e => e.Variant)
                .WithMany(v => v.Vehicles)
                .HasForeignKey(e => e.VariantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BuyRequest>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Status).IsRequired().HasConversion<int>();
            entity.Property(e => e.TotalAmount).HasPrecision(18, 2);
            entity.HasIndex(e => e.ManufacturerId);
            entity.HasIndex(e => e.AgencyId);

            entity.HasOne(e => e.Manufacturer)
                .WithMany()
                .HasForeignKey(e => e.ManufacturerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BuyRequestItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.HasIndex(e => e.VehicleId).IsUnique();

            entity.HasOne(e => e.BuyRequest)
                .WithMany(r => r.Items)
                .HasForeignKey(e => e.BuyRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Vehicle)
                .WithMany()
                .HasForeignKey(e => e.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

/// <summary>
/// Used by <c>dotnet ef</c> to create migrations; no database connection is opened.
/// </summary>
public class ManufacturerDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ManufacturerDbContext>
{
    public ManufacturerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ManufacturerDbContext>()
            .UseSqlServer("Server=localhost;Database=SupaDupaManufacturer;Trusted_Connection=True;TrustServerCertificate=true;")
            .Options;

        return new ManufacturerDbContext(options, AnonymousCurrentUser.Instance);
    }
}
