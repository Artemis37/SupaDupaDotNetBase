using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shared.Infrastructure.Data;

namespace IntegrationTests.Infrastructure;

/// <summary>
/// Hosts one service in memory with the given configuration and SQLite instead of SQL Server.
/// The services don't create their schema (Liquibase does that for SQL Server), so
/// <paramref name="createSchema"/> builds it from the EF model once the host has started.
/// </summary>
public sealed class ServiceFactory<TEntryPoint> : WebApplicationFactory<TEntryPoint>
    where TEntryPoint : class
{
    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly Func<IServiceProvider, Task> _createSchema;
    private readonly Action<IServiceCollection>? _configureServices;

    public ServiceFactory(
        IReadOnlyDictionary<string, string> settings,
        Func<IServiceProvider, Task> createSchema,
        Action<IServiceCollection>? configureServices = null)
    {
        _settings = settings;
        _createSchema = createSchema;
        _configureServices = configureServices;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<DbProviderConfigurator>((options, connectionString) => options.UseSqlite(connectionString));
            services.AddSingleton<DatabaseWiper>(WipeSqliteAsync);
            _configureServices?.Invoke(services);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        _createSchema(host.Services).GetAwaiter().GetResult();
        return host;
    }

    private static async Task WipeSqliteAsync(DbContext db)
    {
        var deletes = db.Model.GetEntityTypes().Select(e => e.GetTableName()).Distinct().Select(table => $"DELETE FROM \"{table}\";");

        // One connection for all three: SQLite keeps the switch per connection.
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        await db.Database.ExecuteSqlRawAsync(string.Concat(deletes));
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON;");
    }
}
