namespace Shared.Application.Security;

public static class Roles
{
    public const string Manufacturer = "Manufacturer";
    public const string Agency = "Agency";
}

public static class ClaimNames
{
    public const string Subject = "sub";
    public const string TenantId = "tenant_id";
    public const string Role = "role";
    public const string Username = "unique_name";
}
