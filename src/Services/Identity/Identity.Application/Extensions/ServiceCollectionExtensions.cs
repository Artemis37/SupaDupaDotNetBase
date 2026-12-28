using Identity.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Extensions;
using Shared.Application.Security;

namespace Identity.Application.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
    {
        services.AddOptions<JwtSettings>().BindConfiguration(JwtSettings.SectionName);
        services.AddOptions<AdminOptions>().BindConfiguration(AdminOptions.SectionName);
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();

        services.AddMessaging(typeof(ServiceCollectionExtensions).Assembly);

        return services;
    }
}
