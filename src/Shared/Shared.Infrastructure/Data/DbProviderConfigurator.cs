using Microsoft.EntityFrameworkCore;

namespace Shared.Infrastructure.Data;

/// <summary>
/// Applies the database provider to a DbContext options builder. SQL Server by default;
/// tests replace the registered singleton to run against SQLite.
/// </summary>
public delegate void DbProviderConfigurator(DbContextOptionsBuilder builder, string connectionString);

public static class DbProviderConfigurators
{
    public static readonly DbProviderConfigurator SqlServer = (builder, connectionString) =>
        builder.UseSqlServer(connectionString, sqlServerOptions =>
            sqlServerOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(30),
                errorNumbersToAdd: null));
}
