using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shared.Infrastructure.Data;
using Shared.Infrastructure.Sharding;

namespace Shared.Infrastructure.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services)
        {
            services.TryAddSingleton<DbProviderConfigurator>(DbProviderConfigurators.SqlServer);
            services.TryAddSingleton<DatabaseWiper>(DatabaseWipe.SqlServer);

            return services;
        }

        /// <summary>
        /// Registers a single-database DbContext whose connection string is read (lazily) from
        /// <c>ConnectionStrings:{connectionStringName}</c>.
        /// </summary>
        public static IServiceCollection AddServiceDbContext<TContext>(this IServiceCollection services, string connectionStringName)
            where TContext : DbContext
        {
            services.AddSharedInfrastructure();

            services.AddDbContext<TContext>((sp, options) =>
            {
                var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(connectionStringName);
                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    throw new InvalidOperationException($"Connection string '{connectionStringName}' is not configured.");
                }

                sp.GetRequiredService<DbProviderConfigurator>()(options, connectionString);
            });

            return services;
        }

        /// <summary>
        /// Registers consistent-hash sharding bound to the <c>Sharding</c> configuration section.
        /// </summary>
        public static IServiceCollection AddConsistentHashSharding(this IServiceCollection services)
        {
            services.AddSharedInfrastructure();

            services.AddOptions<ShardingOptions>()
                .BindConfiguration(ShardingOptions.SectionName)
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.TryAddSingleton<IShardResolver, ShardResolver>();

            return services;
        }
    }
}
