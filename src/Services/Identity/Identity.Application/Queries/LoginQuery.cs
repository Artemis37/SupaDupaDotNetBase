using System.ComponentModel.DataAnnotations;
using Identity.Application.Dtos;
using Identity.Application.Services;
using Identity.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Identity.Application.Queries;

public class LoginQuery : IQuery<LoginResponse?>
{
    [Required(ErrorMessage = "Username is required")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required")]
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Returns a token for valid credentials, or <c>null</c> when the username or password is wrong.
/// </summary>
[Logging]
[Validation]
public class LoginQueryHandler : IQueryHandler<LoginQuery, LoginResponse?>
{
    private readonly IAccountRepository _accountRepository;
    private readonly IJwtTokenGenerator _tokenGenerator;

    public LoginQueryHandler(IAccountRepository accountRepository, IJwtTokenGenerator tokenGenerator)
    {
        _accountRepository = accountRepository;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<LoginResponse?> Handle(LoginQuery query)
    {
        var account = await _accountRepository.GetByUsernameAsync(query.Username.Trim().ToLowerInvariant());
        if (account == null)
        {
            return null;
        }

        if (!BCrypt.Net.BCrypt.Verify(query.Password, account.PasswordHash))
        {
            return null;
        }

        var (token, expiresAt) = _tokenGenerator.Generate(account);

        return new LoginResponse
        {
            Token = token,
            ExpiresAt = expiresAt,
            TenantId = account.TenantId,
            Role = account.Role
        };
    }
}
