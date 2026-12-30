using Microsoft.EntityFrameworkCore;

namespace Shared.Infrastructure.Data;

/// <summary>
/// Deletes all rows of the database behind a DbContext. <see cref="DatabaseWipe.SqlServer"/> by default;
/// tests replace the registered singleton, because they run against SQLite.
/// </summary>
public delegate Task DatabaseWiper(DbContext db);

// @ADR-main-control-002
/// <summary>The wipe of the Lab and of the seeder. Liquibase's own tables (DATABASECHANGELOG*) are never touched.</summary>
public static class DatabaseWipe
{
    // @NFR-main-control-001
    /// <summary>
    /// Empties every table in one transaction: drops the foreign keys, truncates (which also resets IDENTITY), then
    /// re-creates the same foreign keys. TRUNCATE and DDL are transactional in SQL Server, so a failure rolls it all back.
    /// </summary>
    public const string Sql = """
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

    // Longer than the usual 30 seconds, because a table can only be truncated once the queries that read it have ended.
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    public static readonly DatabaseWiper SqlServer = async db =>
    {
        db.Database.SetCommandTimeout(Timeout);
        await db.Database.ExecuteSqlRawAsync(Sql);
    };
}
