using Manufacturer.Domain.Repositories;
using Manufacturer.Infrastructure.Data;
using Manufacturer.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.Application.Interfaces;
using Shared.Infrastructure.Data;
using Shared.Infrastructure.Extensions;

namespace Manufacturer.Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public const string ConnectionStringName = "Manufacturer";

    public static IServiceCollection AddManufacturerInfrastructure(this IServiceCollection services)
    {
        services.AddServiceDbContext<ManufacturerDbContext>(ConnectionStringName);
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ManufacturerDbContext>());

        services.AddScoped<IManufacturerRepository, ManufacturerRepository>();
        services.AddScoped<IVehicleModelRepository, VehicleModelRepository>();
        services.AddScoped<IVehicleVariantRepository, VehicleVariantRepository>();
        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IBuyRequestRepository, BuyRequestRepository>();

        return services;
    }

    public static async Task InitializeManufacturerDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Manufacturer.Database");

        logger.LogInformation("Initializing Manufacturer database...");
        await scope.ServiceProvider.GetRequiredService<ManufacturerDbContext>().Database.InitializeAsync();
        logger.LogInformation("Manufacturer database is ready.");
    }
}
