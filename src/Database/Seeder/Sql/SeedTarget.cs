using Microsoft.Data.SqlClient;

namespace Database.Seeder.Sql;

/// <summary>One database the seeder writes to, and the tables Liquibase must have created in it.</summary>
internal sealed class SeedTarget
{
    public SeedTarget(string label, string connectionString, IReadOnlyList<string> requiredTables)
    {
        Label = label;
        ConnectionString = connectionString;
        RequiredTables = requiredTables;

        var builder = new SqlConnectionStringBuilder(connectionString);
        Server = builder.DataSource;
        Database = builder.InitialCatalog;
    }

    public string Label { get; }
    public string ConnectionString { get; }
    public IReadOnlyList<string> RequiredTables { get; }
    public string Server { get; }
    public string Database { get; }

    /// <summary>localhost, 127.0.0.1, ::1, ".", "(local)", LocalDB or this machine's name, with any port or instance.</summary>
    public bool IsLocalServer
    {
        get
        {
            var host = Server.Trim();
            if (host.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase)) host = host[4..];
            int comma = host.IndexOf(',');
            if (comma >= 0) host = host[..comma];
            int slash = host.IndexOf('\\');
            if (slash >= 0) host = host[..slash];
            host = host.Trim().ToLowerInvariant();

            return host is "localhost" or "127.0.0.1" or "::1" or "[::1]" or "." or "(local)" or "(localdb)"
                   || host.EndsWith(".localhost", StringComparison.Ordinal)
                   || host == Environment.MachineName.ToLowerInvariant();
        }
    }
}
