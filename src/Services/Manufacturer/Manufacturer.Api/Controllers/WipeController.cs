using Manufacturer.Infrastructure.Data;
using Shared.Infrastructure.Data;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

public class WipeController : WipeControllerBase
{
    private readonly ManufacturerDbContext _db;
    private readonly DatabaseWiper _wipe;

    public WipeController(ManufacturerDbContext db, DatabaseWiper wipe)
    {
        _db = db;
        _wipe = wipe;
    }

    protected override Task WipeAsync() => _wipe(_db);
}
