using Identity.Domain.Enums;

namespace Identity.Application.Dtos;

public class RegisterResponse
{
    public int AccountId { get; set; }
    public Guid TenantId { get; set; }
    public string Username { get; set; } = string.Empty;
    public AccountRole Role { get; set; }
}

public class LoginResponse
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public Guid TenantId { get; set; }
    public AccountRole Role { get; set; }
}
