using Identity.Domain.Repositories;
using Identity.Infrastructure.Data;
using Identity.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.Infrastructure.Data;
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

    public static async Task InitializeIdentityDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Identity.Database");

        logger.LogInformation("Initializing Identity database...");
        await scope.ServiceProvider.GetRequiredService<AccountDbContext>().Database.InitializeAsync();
        logger.LogInformation("Identity database is ready.");
    }
}
