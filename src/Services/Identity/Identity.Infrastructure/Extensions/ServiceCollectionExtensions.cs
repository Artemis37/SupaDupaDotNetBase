using Identity.Domain.Repositories;
using Identity.Infrastructure.Data;
using Identity.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Extensions;

namespace Identity.Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public const string ConnectionStringName = "Identity";

    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services)
    {
        services.AddServiceDbContext<AccountDbContext>(ConnectionStringName);
        services.AddScoped<IAccountRepository, AccountRepository>();

        return services;
    }
}
