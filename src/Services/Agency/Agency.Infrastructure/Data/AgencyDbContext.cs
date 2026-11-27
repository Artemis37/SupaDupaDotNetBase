using System.Linq.Expressions;
using Agency.Domain.Interfaces;
using Agency.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Shared.Application.Security;
using Shared.Infrastructure.Data;

namespace Agency.Infrastructure.Data;

/// <summary>
/// DbContext of one Agency shard. Every shard has the same schema; <see cref="AgencyDbContextFactory"/>
/// picks the shard of the calling agency. Agency-owned rows are filtered to the calling agency.
/// </summary>
public class AgencyDbContext : AuditableDbContext
{
    public AgencyDbContext(DbContextOptions<AgencyDbContext> options, ICurrentUser currentUser)
        : base(options, currentUser)
    {
    }

    /// <summary>Read by the agency query filter for every query (per context instance).</summary>
    public Guid CurrentAgencyId => CurrentUser.TenantId ?? Guid.Empty;

    public DbSet<AgencyProfile> Agencies => Set<AgencyProfile>();
    public DbSet<VehicleModel> VehicleModels => Set<VehicleModel>();
    public DbSet<VehicleVariant> VehicleVariants => Set<VehicleVariant>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<ImportedVehicle> ImportedVehicles => Set<ImportedVehicle>();
    public DbSet<VehicleTransaction> VehicleTransactions => Set<VehicleTransaction>();
    public DbSet<Customer> Customers => Set<Customer>();

    protected override IEnumerable<Expression> GetAdditionalQueryFilters(Type clrType, ParameterExpression entity)
    {
        if (typeof(IAgencyOwned).IsAssignableFrom(clrType))
        {
            // e.AgencyId == this.CurrentAgencyId  (EF evaluates CurrentAgencyId on the context running the query)
            yield return Expression.Equal(
                Expression.Property(entity, nameof(IAgencyOwned.AgencyId)),
                Expression.Property(Expression.Constant(this), nameof(CurrentAgencyId)));
        }
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AgencyProfile>(entity =>
        {
            entity.ToTable("Agencies");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Address).HasMaxLength(300);
        });

        // Copies of Manufacturer service data keep the Manufacturer service's ids.
        modelBuilder.Entity<VehicleModel>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.ManufacturerName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Type).IsRequired().HasConversion<int>();
        });

        modelBuilder.Entity<VehicleVariant>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.ManufacturerPrice).HasPrecision(18, 2);

            entity.HasOne(e => e.Model)
                .WithMany(m => m.Variants)
                .HasForeignKey(e => e.ModelId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Vehicle>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Vin).IsRequired().HasMaxLength(17);
            entity.Property(e => e.Color).IsRequired().HasMaxLength(50);
            entity.HasIndex(e => e.Vin).IsUnique();

            entity.HasOne(e => e.Variant)
                .WithMany()
                .HasForeignKey(e => e.VariantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ImportedVehicle>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PurchasePrice).HasPrecision(18, 2);
            entity.Property(e => e.SalePrice).HasPrecision(18, 2);
            entity.Property(e => e.Status).IsRequired().HasConversion<int>();
            entity.Property(e => e.ConcurrencyStamp).IsConcurrencyToken();

            entity.HasIndex(e => e.VehicleId).IsUnique();
            entity.HasIndex(e => new { e.AgencyId, e.Status });

            entity.HasOne<AgencyProfile>()
                .WithMany()
                .HasForeignKey(e => e.AgencyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Vehicle)
                .WithMany()
                .HasForeignKey(e => e.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Customer)
                .WithMany()
                .HasForeignKey(e => e.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<VehicleTransaction>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Type).IsRequired().HasConversion<int>();
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.AgencyId, e.OccurredAt });

            entity.HasOne<AgencyProfile>()
                .WithMany()
                .HasForeignKey(e => e.AgencyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.ImportedVehicle)
                .WithMany()
                .HasForeignKey(e => e.ImportedVehicleId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Customer)
                .WithMany()
                .HasForeignKey(e => e.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.FullName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Email).HasMaxLength(254);
            entity.Property(e => e.PhoneNumber).HasMaxLength(30);
            entity.HasIndex(e => e.AgencyId);

            entity.HasOne<AgencyProfile>()
                .WithMany()
                .HasForeignKey(e => e.AgencyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

/// <summary>
/// Used by <c>dotnet ef</c> to create migrations (the same migrations are applied to every shard);
/// no database connection is opened.
/// </summary>
public class AgencyDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AgencyDbContext>
{
    public AgencyDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AgencyDbContext>()
            .UseSqlServer("Server=localhost;Database=SupaDupaAgencyShard;Trusted_Connection=True;TrustServerCertificate=true;")
            .Options;

        return new AgencyDbContext(options, AnonymousCurrentUser.Instance);
    }
}
