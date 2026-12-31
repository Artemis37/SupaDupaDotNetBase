using Identity.Application.Dtos;
using Identity.Application.Services;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using Microsoft.Extensions.Options;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;

namespace Identity.Application.Queries;

/// <summary>Everyone who can log in as admin: first the one from the settings, if there is one, then those in the database.</summary>
public class GetAdminAccountsQuery : IQuery<List<AdminAccountDto>>
{
}

[Logging]
public class GetAdminAccountsQueryHandler : IQueryHandler<GetAdminAccountsQuery, List<AdminAccountDto>>
{
    private readonly IAccountRepository _accountRepository;
    private readonly AdminOptions _admin;

    public GetAdminAccountsQueryHandler(IAccountRepository accountRepository, IOptions<AdminOptions> admin)
    {
        _accountRepository = accountRepository;
        _admin = admin.Value;
    }

    public async Task<List<AdminAccountDto>> Handle(GetAdminAccountsQuery query)
    {
        var accounts = await _accountRepository.GetByRoleAsync(AccountRole.Admin);

        var admins = accounts.Select(a => new AdminAccountDto { Id = a.Id, Username = a.Username, CreatedAt = a.CreatedAt });
        if (_admin.IsConfigured)
        {
            admins = admins.Prepend(new AdminAccountDto { Username = _admin.Username });
        }

        return admins.ToList();
    }
}
