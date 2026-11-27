using Identity.Domain.Enums;

namespace Identity.Domain.Models;

/// <summary>
/// A login account. <see cref="TenantId"/> is the id of the manufacturer or agency the account acts for;
/// it is put in the JWT and used by the other services as their tenant key (and Agency's shard key).
/// </summary>
public class Account
{
    public int Id { get; set; }
    public Guid TenantId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public AccountRole Role { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
