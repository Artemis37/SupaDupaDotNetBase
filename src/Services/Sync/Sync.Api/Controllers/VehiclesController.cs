using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Application.Models;
using Shared.Web.Controllers;
using Sync.Api.Data;

namespace Sync.Api.Controllers;

/// <summary>The local copies. They are as fresh as the last sync. Open to any authenticated account.</summary>
[Route("api/vehicles")]
public class VehiclesController : ApiControllerBase
{
    private readonly SyncDbContext _db;

    public VehiclesController(SyncDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<SyncedVehicle>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery, Range(1, int.MaxValue)] int pageNumber = 1,
        [FromQuery, Range(1, 100)] int pageSize = 10)
    {
        var vehicles = _db.SyncedVehicles.AsNoTracking();

        return Success(new PagedResult<SyncedVehicle>
        {
            Items = await vehicles.OrderBy(v => v.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(),
            TotalCount = await vehicles.CountAsync(),
            PageNumber = pageNumber,
            PageSize = pageSize
        }, "Vehicles retrieved successfully");
    }
}
