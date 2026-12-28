using System.ComponentModel.DataAnnotations;
using Identity.Application.Attributes;
using Identity.Application.Dtos;
using Identity.Domain.Enums;
using Identity.Domain.Models;
using Identity.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Identity.Application.Commands;

public class RegisterAccountCommand : ICommand<RegisterResponse>
{
    [Required(ErrorMessage = "Username is required")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 50 characters")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 100 characters")]
    [StrongPassword]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password confirmation is required")]
    [Compare(nameof(Password), ErrorMessage = "Password and confirmation password do not match")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [AllowedValues(AccountRole.Manufacturer, AccountRole.Agency, ErrorMessage = "Role must be Manufacturer or Agency")]
    public AccountRole Role { get; set; }
}

[Logging]
[Validation]
public class RegisterAccountCommandHandler : ICommandHandler<RegisterAccountCommand, RegisterResponse>
{
    private readonly IAccountRepository _accountRepository;

    public RegisterAccountCommandHandler(IAccountRepository accountRepository)
    {
        _accountRepository = accountRepository;
    }

    public async Task<Result<RegisterResponse>> Handle(RegisterAccountCommand command)
    {
        var username = command.Username.Trim().ToLowerInvariant();

        var existingAccount = await _accountRepository.GetByUsernameAsync(username);
        if (existingAccount != null)
        {
            return Result<RegisterResponse>.Fail("Username is already taken");
        }

        var account = new Account
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(command.Password),
            TenantId = Guid.CreateVersion7(),
            Role = command.Role,
            CreatedAt = DateTime.UtcNow
        };

        await _accountRepository.AddAsync(account);
        await _accountRepository.SaveChangesAsync();

        return Result<RegisterResponse>.Ok(new RegisterResponse
        {
            AccountId = account.Id,
            TenantId = account.TenantId,
            Username = account.Username,
            Role = account.Role
        });
    }
}
