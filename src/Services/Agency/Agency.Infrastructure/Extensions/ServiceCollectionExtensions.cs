using Agency.Application.Ports;
using Agency.Domain.Repositories;
using Agency.Infrastructure.Data;
using Agency.Infrastructure.Http;
using Agency.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shared.Application.Interfaces;
using Shared.Application.Security;
using Shared.Infrastructure.Data;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.Sharding;

namespace Agency.Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAgencyInfrastructure(this IServiceCollection services)
    {
        services.AddConsistentHashSharding();
        services.AddSingleton<AgencyDbContextFactory>();

        // One DbContext per request, connected to the calling agency's shard.
        services.AddScoped(sp =>
        {
            var currentUser = sp.GetRequiredService<ICurrentUser>();
            if (currentUser.TenantId is not { } agencyId)
            {
                throw new InvalidOperationException("The agency id is missing from the token, so no shard can be selected.");
            }

            return sp.GetRequiredService<AgencyDbContextFactory>().CreateForAgency(agencyId, currentUser);
        });
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AgencyDbContext>());

        services.AddScoped<IAgencyRepository, AgencyRepository>();
        services.AddScoped<IVehicleCatalogRepository, VehicleCatalogRepository>();
        services.AddScoped<IImportedVehicleRepository, ImportedVehicleRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IVehicleTransactionRepository, VehicleTransactionRepository>();

        return services;
    }

    /// <summary>
    /// Registers the typed HTTP client for the Manufacturer service (<c>Services:Manufacturer</c> configuration).
    /// Chain <c>AddHttpMessageHandler</c> on the result to forward the caller's token.
    /// </summary>
    public static IHttpClientBuilder AddManufacturerClient(this IServiceCollection services)
    {
        services.AddOptions<ManufacturerServiceOptions>()
            .BindConfiguration(ManufacturerServiceOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services.AddHttpClient<IManufacturerClient, ManufacturerClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<ManufacturerServiceOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });
    }

    /// <summary>Creates/migrates every configured shard.</summary>
    public static async Task InitializeAgencyDatabasesAsync(this IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Agency.Database");
        var shardResolver = services.GetRequiredService<IShardResolver>();
        var factory = services.GetRequiredService<AgencyDbContextFactory>();

        logger.LogInformation("Initializing {ShardCount} agency shard databases...", shardResolver.AllShards.Count);

        foreach (var shard in shardResolver.AllShards)
        {
            try
            {
                await using var context = factory.Create(shard, AnonymousCurrentUser.Instance);
                await context.Database.InitializeAsync();
                logger.LogInformation("Agency shard {ShardName} is ready.", shard.Name);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error initializing agency shard {ShardName}", shard.Name);
            }
        }
    }
}
