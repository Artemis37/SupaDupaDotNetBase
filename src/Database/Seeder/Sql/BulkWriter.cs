using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace Database.Seeder.Sql;

/// <summary>Streams generated rows into a table with <see cref="SqlBulkCopy"/> (table lock, batched, no DataTable).</summary>
internal sealed class BulkWriter
{
    private readonly int _batchSize;

    public BulkWriter(int batchSize)
    {
        _batchSize = batchSize;
    }

    /// <param name="keepIdentity">Insert the generated ids into an IDENTITY column instead of letting SQL Server number the rows.</param>
    /// <param name="orderedBy">Column the rows are already sorted by (the clustered key), so SQL Server doesn't sort them again.</param>
    public async Task WriteAsync(
        SeedTarget target, string table, string[] columns, IEnumerable<object?[]> rows, bool keepIdentity = false, string? orderedBy = null)
    {
        var stopwatch = Stopwatch.StartNew();
        await using var connection = new SqlConnection(target.ConnectionString);
        await connection.OpenAsync();

        var options = SqlBulkCopyOptions.TableLock | (keepIdentity ? SqlBulkCopyOptions.KeepIdentity : SqlBulkCopyOptions.Default);
        using var bulkCopy = new SqlBulkCopy(connection, options, null)
        {
            DestinationTableName = $"[dbo].[{table}]",
            BatchSize = _batchSize,
            BulkCopyTimeout = 0,
            EnableStreaming = true,
            NotifyAfter = _batchSize * 10
        };

        foreach (var column in columns) bulkCopy.ColumnMappings.Add(column, column);
        if (orderedBy != null) bulkCopy.ColumnOrderHints.Add(orderedBy, SortOrder.Ascending);

        bulkCopy.SqlRowsCopied += (_, e) =>
            Log.Info(target.Label, $"  {table}: {e.RowsCopied:N0} rows ({e.RowsCopied / Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001):N0}/s)");

        using var reader = new RowReader(rows, columns);
        await bulkCopy.WriteToServerAsync(reader);

        Log.Info(target.Label, $"{table}: {reader.RowsRead:N0} rows in {stopwatch.Elapsed.TotalSeconds:N1}s");
    }
}
