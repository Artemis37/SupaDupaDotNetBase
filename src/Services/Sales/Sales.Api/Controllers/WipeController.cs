using Sales.Api.Data;
using Shared.Infrastructure.Data;
using Shared.Web.Controllers;

namespace Sales.Api.Controllers;

public class WipeController : WipeControllerBase
{
    private readonly SalesDbContext _db;
    private readonly DatabaseWiper _wipe;

    public WipeController(SalesDbContext db, DatabaseWiper wipe)
    {
        _db = db;
        _wipe = wipe;
    }

    protected override Task WipeAsync() => _wipe(_db);
}
