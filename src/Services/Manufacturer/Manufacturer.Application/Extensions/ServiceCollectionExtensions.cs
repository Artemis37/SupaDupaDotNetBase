using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Extensions;

namespace Manufacturer.Application.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddManufacturerApplication(this IServiceCollection services)
    {
        services.AddMessaging(typeof(ServiceCollectionExtensions).Assembly);

        return services;
    }
}
