using Shared.Infrastructure.Data;
using Shared.Web.Controllers;
using Sync.Api.Data;

namespace Sync.Api.Controllers;

public class WipeController : WipeControllerBase
{
    private readonly SyncDbContext _db;
    private readonly DatabaseWiper _wipe;

    public WipeController(SyncDbContext db, DatabaseWiper wipe)
    {
        _db = db;
        _wipe = wipe;
    }

    protected override Task WipeAsync() => _wipe(_db);
}
