using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Infrastructure;

namespace Shared.Application.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers every command/query handler found in <paramref name="assemblies"/> plus the <see cref="Messages"/> dispatcher.
    /// </summary>
    public static IServiceCollection AddMessaging(this IServiceCollection services, params Assembly[] assemblies)
    {
        foreach (Assembly assembly in assemblies)
        {
            HandlersRegistration.Register(services, assembly);
        }

        services.AddScoped<Messages>();

        return services;
    }
}
