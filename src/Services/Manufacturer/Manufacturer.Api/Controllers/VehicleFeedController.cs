using Manufacturer.Application.Dtos;
using Manufacturer.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

[Route("api/vehicle-feed")]
[Authorize(Roles = Roles.Service + "," + Roles.Admin)]
public class VehicleFeedController : ApiControllerBase
{
    /// <summary>Every manufacturer's vehicles by id, for the Sync service. An empty page means the end.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<VehicleFeedItemDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] int afterId = 0, [FromQuery] int take = 500)
    {
        var result = await Messages.Dispatch(new GetVehicleFeedQuery { AfterId = afterId, Take = take });
        return Success(result, "Vehicles retrieved successfully");
    }
}
