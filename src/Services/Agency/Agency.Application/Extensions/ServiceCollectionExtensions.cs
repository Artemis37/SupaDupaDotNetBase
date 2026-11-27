using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Extensions;

namespace Agency.Application.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAgencyApplication(this IServiceCollection services)
    {
        services.AddMessaging(typeof(ServiceCollectionExtensions).Assembly);

        return services;
    }
}
