using Manufacturer.Domain.Repositories;
using Manufacturer.Infrastructure.Data;
using Manufacturer.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Interfaces;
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
        services.AddScoped<IMarketRepository, MarketRepository>();

        return services;
    }
}
