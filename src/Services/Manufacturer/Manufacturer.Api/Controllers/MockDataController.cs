using Manufacturer.Application.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

[Route("api/mock-data")]
[Authorize(Roles = Roles.Admin)]
public class MockDataController : ApiControllerBase
{
    /// <summary>Adds up to 10000 random vehicles, so there is something to sync and sell. Returns how many were added.</summary>
    [HttpPost("vehicles")]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateVehicles([FromBody] CreateMockVehiclesCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Mock vehicles created");
    }
}
