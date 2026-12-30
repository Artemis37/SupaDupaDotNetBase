using Identity.Infrastructure.Data;
using Shared.Infrastructure.Data;
using Shared.Web.Controllers;

namespace Identity.Api.Controllers;

public class WipeController : WipeControllerBase
{
    private readonly AccountDbContext _db;
    private readonly DatabaseWiper _wipe;

    public WipeController(AccountDbContext db, DatabaseWiper wipe)
    {
        _db = db;
        _wipe = wipe;
    }

    protected override Task WipeAsync() => _wipe(_db);
}
