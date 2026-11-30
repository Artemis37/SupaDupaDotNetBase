using Database.Seeder.Generation;
using Database.Seeder.Sql;

namespace Database.Seeder.Writers;

/// <summary>One login per manufacturer and per agency, all with the same password, so you can sign in as any tenant.</summary>
internal static class IdentityWriter
{
    public static Task WriteAsync(BulkWriter writer, SeedTarget target, SeedData data, string password)
    {
        // One hash for every account: BCrypt is deliberately slow, and it's the same dev password anyway.
        var passwordHash = BCrypt.Net.BCrypt.HashPassword(password);

        string[] columns = ["Id", "TenantId", "Username", "PasswordHash", "Role", "CreatedAt", "UpdatedAt"];
        return writer.WriteAsync(target, "Accounts", columns, Rows(), keepIdentity: true, orderedBy: "Id");

        IEnumerable<object?[]> Rows()
        {
            var row = new object?[columns.Length];
            foreach (var manufacturer in data.Manufacturers)
            {
                Fill(row, manufacturer.AccountId, manufacturer.Id, manufacturer.Username, "Manufacturer", manufacturer.CreatedAt);
                yield return row;
            }

            foreach (var agency in data.Agencies)
            {
                Fill(row, agency.AccountId, agency.Id, agency.Username, "Agency", agency.CreatedAt);
                yield return row;
            }
        }

        void Fill(object?[] row, int id, Guid tenantId, string username, string role, DateTime createdAt)
        {
            row[0] = id;
            row[1] = tenantId;
            row[2] = username;
            row[3] = passwordHash;
            row[4] = role; // stored as the AccountRole name
            row[5] = createdAt.AddMinutes(-5);
            row[6] = null;
        }
    }
}
