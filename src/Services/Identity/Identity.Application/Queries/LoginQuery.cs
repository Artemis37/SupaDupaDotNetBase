using System.ComponentModel.DataAnnotations;
using Identity.Application.Dtos;
using Identity.Application.Services;
using Identity.Domain.Enums;
using Identity.Domain.Models;
using Identity.Domain.Repositories;
using Microsoft.Extensions.Options;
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
    private readonly AdminOptions _admin;

    public LoginQueryHandler(IAccountRepository accountRepository, IJwtTokenGenerator tokenGenerator, IOptions<AdminOptions> admin)
    {
        _accountRepository = accountRepository;
        _tokenGenerator = tokenGenerator;
        _admin = admin.Value;
    }

    public async Task<LoginResponse?> Handle(LoginQuery query)
    {
        if (_admin.Matches(query.Username.Trim(), query.Password))
        {
            return CreateResponse(new Account { Username = _admin.Username, Role = AccountRole.Admin });
        }

        var account = await _accountRepository.GetByUsernameAsync(query.Username.Trim().ToLowerInvariant());
        if (account == null)
        {
            return null;
        }

        if (!BCrypt.Net.BCrypt.Verify(query.Password, account.PasswordHash))
        {
            return null;
        }

        return CreateResponse(account);
    }

    private LoginResponse CreateResponse(Account account)
    {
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
