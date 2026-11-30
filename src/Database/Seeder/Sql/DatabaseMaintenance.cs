using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace Database.Seeder.Sql;

/// <summary>Checks, wipe and post-load work on a target database. Liquibase's own tables (DATABASECHANGELOG*) are never touched.</summary>
internal static class DatabaseMaintenance
{
    private const string UserTables = """
        SELECT QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
        FROM sys.tables t
        WHERE t.is_ms_shipped = 0 AND t.name NOT LIKE N'DATABASECHANGELOG%'
        ORDER BY t.name;
        """;

    /// <summary>
    /// Empties every table in one transaction: drops the foreign keys, truncates (which also resets IDENTITY), then
    /// re-creates the same foreign keys. TRUNCATE and DDL are transactional in SQL Server, so a failure rolls it all back.
    /// </summary>
    private const string WipeSql = """
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;

        DECLARE @drop nvarchar(max), @truncate nvarchar(max), @add nvarchar(max);

        SELECT @drop = STRING_AGG(CAST(N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
                + N' DROP CONSTRAINT ' + QUOTENAME(fk.name) AS nvarchar(max)), N'; ')
        FROM sys.foreign_keys fk
        JOIN sys.tables t ON t.object_id = fk.parent_object_id;

        SELECT @add = STRING_AGG(CAST(N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(pt.schema_id)) + N'.' + QUOTENAME(pt.name)
                + N' WITH CHECK ADD CONSTRAINT ' + QUOTENAME(fk.name)
                + N' FOREIGN KEY (' + c.ParentColumns + N') REFERENCES '
                + QUOTENAME(SCHEMA_NAME(rt.schema_id)) + N'.' + QUOTENAME(rt.name) + N' (' + c.ReferencedColumns + N')'
                + CASE fk.delete_referential_action WHEN 1 THEN N' ON DELETE CASCADE' WHEN 2 THEN N' ON DELETE SET NULL'
                                                    WHEN 3 THEN N' ON DELETE SET DEFAULT' ELSE N'' END
                + CASE fk.update_referential_action WHEN 1 THEN N' ON UPDATE CASCADE' WHEN 2 THEN N' ON UPDATE SET NULL'
                                                    WHEN 3 THEN N' ON UPDATE SET DEFAULT' ELSE N'' END
                AS nvarchar(max)), N'; ')
        FROM sys.foreign_keys fk
        JOIN sys.tables pt ON pt.object_id = fk.parent_object_id
        JOIN sys.tables rt ON rt.object_id = fk.referenced_object_id
        CROSS APPLY (
            SELECT STRING_AGG(QUOTENAME(pc.name), N', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id) AS ParentColumns,
                   STRING_AGG(QUOTENAME(rc.name), N', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id) AS ReferencedColumns
            FROM sys.foreign_key_columns fkc
            JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
            JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
            WHERE fkc.constraint_object_id = fk.object_id
        ) c;

        SELECT @truncate = STRING_AGG(CAST(N'TRUNCATE TABLE ' + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
                AS nvarchar(max)), N'; ')
        FROM sys.tables t
        WHERE t.is_ms_shipped = 0 AND t.name NOT LIKE N'DATABASECHANGELOG%';

        IF @drop IS NOT NULL EXEC sys.sp_executesql @drop;
        IF @truncate IS NOT NULL EXEC sys.sp_executesql @truncate;
        IF @add IS NOT NULL EXEC sys.sp_executesql @add;

        COMMIT TRANSACTION;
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
        await ExecuteAsync(target, WipeSql);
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
