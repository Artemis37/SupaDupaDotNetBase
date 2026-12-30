using Payment.Api.Data;
using Shared.Infrastructure.Data;
using Shared.Web.Controllers;

namespace Payment.Api.Controllers;

public class WipeController : WipeControllerBase
{
    private readonly PaymentDbContext _db;
    private readonly DatabaseWiper _wipe;

    public WipeController(PaymentDbContext db, DatabaseWiper wipe)
    {
        _db = db;
        _wipe = wipe;
    }

    protected override Task WipeAsync() => _wipe(_db);
}
