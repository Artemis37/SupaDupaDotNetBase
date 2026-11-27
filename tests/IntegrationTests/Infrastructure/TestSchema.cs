using Agency.Infrastructure.Data;
using Identity.Infrastructure.Data;
using Manufacturer.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Security;
using Shared.Infrastructure.Sharding;

namespace IntegrationTests.Infrastructure;

/// <summary>
/// Creates the test databases' schema from the EF model. Production schema comes from the Liquibase
/// changelogs in src/Database, which are SQL Server specific and can't run on SQLite.
/// </summary>
public static class TestSchema
{
    public static Task CreateIdentityAsync(IServiceProvider services) => CreateAsync<AccountDbContext>(services);

    public static Task CreateManufacturerAsync(IServiceProvider services) => CreateAsync<ManufacturerDbContext>(services);

    /// <summary>Every configured shard gets the same schema.</summary>
    public static async Task CreateAgencyShardsAsync(IServiceProvider services)
    {
        var factory = services.GetRequiredService<AgencyDbContextFactory>();

        foreach (var shard in services.GetRequiredService<IShardResolver>().AllShards)
        {
            await using var context = factory.Create(shard, AnonymousCurrentUser.Instance);
            await context.Database.EnsureCreatedAsync();
        }
    }

    private static async Task CreateAsync<TContext>(IServiceProvider services) where TContext : DbContext
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TContext>().Database.EnsureCreatedAsync();
    }
}
