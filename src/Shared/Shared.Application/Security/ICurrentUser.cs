namespace Shared.Application.Security;

/// <summary>
/// The caller of the current request, as described by the JWT issued by the Identity service.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Identity account id (JWT <c>sub</c>). Used for audit columns.</summary>
    int? AccountId { get; }

    /// <summary>Id of the manufacturer or agency the account belongs to (JWT <c>tenant_id</c>).</summary>
    Guid? TenantId { get; }

    /// <summary>One of <see cref="Roles"/>.</summary>
    string? Role { get; }
}
