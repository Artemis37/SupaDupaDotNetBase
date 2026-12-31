using Identity.Domain.Enums;
using Identity.Domain.Models;
using Identity.Domain.Repositories;
using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Shared.Infrastructure.Data;

namespace Identity.Infrastructure.Repositories;

public class AccountRepository : EfRepository<Account, AccountDbContext>, IAccountRepository
{
    public AccountRepository(AccountDbContext context) : base(context)
    {
    }

    public async Task<Account?> GetByUsernameAsync(string username)
    {
        return await Set
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Username == username);
    }

    public async Task<List<Account>> GetByRoleAsync(AccountRole role)
    {
        return await Set
            .AsNoTracking()
            .Where(a => a.Role == role)
            .OrderBy(a => a.Username)
            .ToListAsync();
    }
}
