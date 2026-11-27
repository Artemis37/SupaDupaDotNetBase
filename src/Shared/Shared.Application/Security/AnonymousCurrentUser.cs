namespace Shared.Application.Security;

/// <summary>
/// Current user used outside a request (startup migrations, design-time tooling, background work).
/// </summary>
public sealed class AnonymousCurrentUser : ICurrentUser
{
    public static readonly AnonymousCurrentUser Instance = new();

    private AnonymousCurrentUser()
    {
    }

    public bool IsAuthenticated => false;
    public int? AccountId => null;
    public Guid? TenantId => null;
    public string? Role => null;
}
