using System.ComponentModel.DataAnnotations;
using Identity.Application.Services;
using Identity.Domain.Enums;
using Identity.Domain.Models;
using Identity.Domain.Repositories;
using Microsoft.Extensions.Options;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Identity.Application.Commands;

/// <summary>Adds an account with the role admin. Returns its id.</summary>
public class CreateAdminAccountCommand : ICommand<int>
{
    [Required(ErrorMessage = "Username is required")]
    [StringLength(255, ErrorMessage = "Username can have at most 255 characters")] // the size of the column
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required")]
    public string Password { get; set; } = string.Empty;
}

[Logging]
[Validation]
public class CreateAdminAccountCommandHandler : ICommandHandler<CreateAdminAccountCommand, int>
{
    private readonly IAccountRepository _accountRepository;
    private readonly AdminOptions _admin;

    public CreateAdminAccountCommandHandler(IAccountRepository accountRepository, IOptions<AdminOptions> admin)
    {
        _accountRepository = accountRepository;
        _admin = admin.Value;
    }

    public async Task<Result<int>> Handle(CreateAdminAccountCommand command)
    {
        var username = command.Username.Trim().ToLowerInvariant();
        if (_admin.HasUsername(username) || await _accountRepository.GetByUsernameAsync(username) != null)
        {
            return Result<int>.Fail("Username is already taken");
        }

        var account = new Account
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(command.Password),
            TenantId = Guid.CreateVersion7(), // an admin acts for no company, but the column is unique
            Role = AccountRole.Admin,
            CreatedAt = DateTime.UtcNow
        };

        await _accountRepository.AddAsync(account);
        await _accountRepository.SaveChangesAsync();

        return Result<int>.Ok(account.Id);
    }
}

/// <summary>Changes the username of an admin account, and its password when there is a new one.</summary>
public class UpdateAdminAccountCommand : ICommand
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Username is required")]
    [StringLength(255, ErrorMessage = "Username can have at most 255 characters")] // the size of the column
    public string Username { get; set; } = string.Empty;

    public string? Password { get; set; }
}

[Logging]
[Validation]
public class UpdateAdminAccountCommandHandler : ICommandHandler<UpdateAdminAccountCommand>
{
    private readonly IAccountRepository _accountRepository;
    private readonly AdminOptions _admin;

    public UpdateAdminAccountCommandHandler(IAccountRepository accountRepository, IOptions<AdminOptions> admin)
    {
        _accountRepository = accountRepository;
        _admin = admin.Value;
    }

    public async Task<Result> Handle(UpdateAdminAccountCommand command)
    {
        var account = await _accountRepository.GetByIdAsync(command.Id);
        if (account is not { Role: AccountRole.Admin })
        {
            return Result.Fail("Admin account not found");
        }

        var username = command.Username.Trim().ToLowerInvariant();
        var other = await _accountRepository.GetByUsernameAsync(username);
        if (_admin.HasUsername(username) || (other != null && other.Id != account.Id))
        {
            return Result.Fail("Username is already taken");
        }

        account.Username = username;
        if (!string.IsNullOrWhiteSpace(command.Password))
        {
            account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(command.Password);
        }
        account.UpdatedAt = DateTime.UtcNow;

        await _accountRepository.UpdateAsync(account);
        await _accountRepository.SaveChangesAsync();

        return Result.Ok();
    }
}

public class DeleteAdminAccountCommand : ICommand
{
    public int Id { get; set; }
}

[Logging]
public class DeleteAdminAccountCommandHandler : ICommandHandler<DeleteAdminAccountCommand>
{
    private readonly IAccountRepository _accountRepository;

    public DeleteAdminAccountCommandHandler(IAccountRepository accountRepository)
    {
        _accountRepository = accountRepository;
    }

    public async Task<Result> Handle(DeleteAdminAccountCommand command)
    {
        var account = await _accountRepository.GetByIdAsync(command.Id);
        if (account is not { Role: AccountRole.Admin })
        {
            return Result.Fail("Admin account not found");
        }

        await _accountRepository.DeleteAsync(account);
        await _accountRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
