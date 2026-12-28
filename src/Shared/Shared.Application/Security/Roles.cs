namespace Shared.Application.Security;

public static class Roles
{
    public const string Manufacturer = "Manufacturer";
    public const string Agency = "Agency";
    public const string Admin = "Admin";

    /// <summary>Another service calling on its own behalf, without a user (e.g. the sync job).</summary>
    public const string Service = "Service";
}

public static class ClaimNames
{
    public const string Subject = "sub";
    public const string TenantId = "tenant_id";
    public const string Role = "role";
    public const string Username = "unique_name";
}
