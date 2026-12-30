using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Shared.Infrastructure.Data;

namespace Database.Seeder.Sql;

/// <summary>
/// Checks, wipe (<see cref="DatabaseWipe"/>) and post-load work on a target database.
/// Liquibase's own tables (DATABASECHANGELOG*) are never touched.
/// </summary>
internal static class DatabaseMaintenance
{
    private const string UserTables = """
        SELECT QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
        FROM sys.tables t
        WHERE t.is_ms_shipped = 0 AND t.name NOT LIKE N'DATABASECHANGELOG%'
        ORDER BY t.name;
        """;

    /// <summary>Disabled nonclustered indexes aren't maintained during the load; they are rebuilt once at the end.</summary>
    private const string DisableIndexesSql = """
        DECLARE @sql nvarchar(max);
        SELECT @sql = STRING_AGG(CAST(N'ALTER INDEX ' + QUOTENAME(i.name) + N' ON ' + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.'
                + QUOTENAME(t.name) + N' DISABLE' AS nvarchar(max)), N'; ')
        FROM sys.indexes i
        JOIN sys.tables t ON t.object_id = i.object_id
        WHERE i.type = 2 AND i.is_disabled = 0 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0
          AND t.is_ms_shipped = 0 AND t.name NOT LIKE N'DATABASECHANGELOG%';
        IF @sql IS NOT NULL EXEC sys.sp_executesql @sql;
        """;

    public static async Task<IReadOnlyList<string>> FindMissingTablesAsync(SeedTarget target)
    {
        await using var connection = await OpenAsync(target);
        await using var command = new SqlCommand("SELECT name FROM sys.tables;", connection);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync()) existing.Add(reader.GetString(0));
        }

        return target.RequiredTables.Where(t => !existing.Contains(t)).ToList();
    }

    public static async Task<string> GetRecoveryModelAsync(SeedTarget target)
    {
        await using var connection = await OpenAsync(target);
        await using var command = new SqlCommand("SELECT recovery_model_desc FROM sys.databases WHERE name = DB_NAME();", connection);
        return (string)(await command.ExecuteScalarAsync() ?? "UNKNOWN");
    }

    public static async Task WipeAsync(SeedTarget target)
    {
        var stopwatch = Stopwatch.StartNew();
        await ExecuteAsync(target, DatabaseWipe.Sql);
        Log.Info(target.Label, $"Wiped all tables in {stopwatch.Elapsed.TotalSeconds:N1}s");
    }

    public static Task DisableNonclusteredIndexesAsync(SeedTarget target) => ExecuteAsync(target, DisableIndexesSql);

    /// <summary>
    /// After the load: rebuilds every index (re-enables the disabled ones, compacts pages, refreshes their statistics),
    /// re-validates the foreign keys (bulk copy skips the checks, which would leave them untrusted by the optimizer),
    /// and moves each IDENTITY past the highest inserted id so the APIs can keep inserting.
    /// </summary>
    public static async Task FinishAsync(SeedTarget target)
    {
        var tables = new List<string>();
        await using (var connection = await OpenAsync(target))
        await using (var command = new SqlCommand(UserTables, connection))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
        }

        foreach (var table in tables)
        {
            var stopwatch = Stopwatch.StartNew();
            var literal = table.Replace("'", "''");
            await ExecuteAsync(target, $"""
                ALTER INDEX ALL ON {table} REBUILD;
                ALTER TABLE {table} WITH CHECK CHECK CONSTRAINT ALL;
                IF OBJECTPROPERTY(OBJECT_ID(N'{literal}'), 'TableHasIdentity') = 1
                    DBCC CHECKIDENT (N'{literal}', RESEED) WITH NO_INFOMSGS;
                """);
            Log.Info(target.Label, $"Rebuilt indexes and checked foreign keys on {table} in {stopwatch.Elapsed.TotalSeconds:N1}s");
        }
    }

    private static async Task<SqlConnection> OpenAsync(SeedTarget target)
    {
        var connection = new SqlConnection(target.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteAsync(SeedTarget target, string sql)
    {
        await using var connection = await OpenAsync(target);
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 0 };
        await command.ExecuteNonQueryAsync();
    }
}
