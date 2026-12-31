using Identity.Domain.Enums;
using Identity.Domain.Models;
using Shared.Application.Interfaces;

namespace Identity.Domain.Repositories;

public interface IAccountRepository : IRepository<Account>
{
    Task<Account?> GetByUsernameAsync(string username);

    /// <summary>Sorted by username.</summary>
    Task<List<Account>> GetByRoleAsync(AccountRole role);
}
