using Agency.Application.Commands;
using Agency.Application.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Agency.Api.Controllers;

[Route("api/imports")]
[Authorize(Roles = Roles.Agency)]
public class ImportsController : ApiControllerBase
{
    /// <summary>
    /// Buys vehicles from a manufacturer through the Manufacturer service and adds them to the agency's stock.
    /// Body: <c>{ "variantId": 1, "quantity": 2 }</c> or <c>{ "vehicleIds": [10, 11] }</c>.
    /// Returns 503 when the Manufacturer service is down (the rest of the Agency service keeps working).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<ImportResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Import([FromBody] ImportVehiclesCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Vehicles imported successfully");
    }
}
