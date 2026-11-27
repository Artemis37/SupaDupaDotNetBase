using Shared.Application.Security;

namespace Manufacturer.Application.Tests;

internal sealed class TestCurrentUser : ICurrentUser
{
    public TestCurrentUser(Guid? tenantId, int? accountId = 1, string? role = Roles.Manufacturer)
    {
        TenantId = tenantId;
        AccountId = accountId;
        Role = role;
    }

    public bool IsAuthenticated => TenantId.HasValue;
    public int? AccountId { get; }
    public Guid? TenantId { get; }
    public string? Role { get; }
}
