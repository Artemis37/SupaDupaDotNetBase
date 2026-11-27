using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Shared.Infrastructure.Data;

public static class DatabaseInitializationExtensions
{
    /// <summary>
    /// Applies migrations on SQL Server. Other providers (SQLite in tests) get the schema created
    /// from the model, because the migrations are generated for SQL Server.
    /// </summary>
    public static async Task InitializeAsync(this DatabaseFacade database, CancellationToken cancellationToken = default)
    {
        if (database.IsSqlServer())
        {
            await database.MigrateAsync(cancellationToken);
        }
        else
        {
            await database.EnsureCreatedAsync(cancellationToken);
        }
    }
}
