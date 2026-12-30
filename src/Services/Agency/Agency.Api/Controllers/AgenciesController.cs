using Agency.Application.Commands;
using Agency.Application.Dtos;
using Agency.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Agency.Api.Controllers;

[Route("api/agencies")]
[Authorize(Roles = Roles.Agency)]
public class AgenciesController : ApiControllerBase
{
    /// <summary>Creates the profile of the calling agency account (stored in the agency's shard).</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateAgencyProfileCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Agency created successfully");
    }

    /// <summary>Corrects the calling agency's profile.</summary>
    [HttpPut("me")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateMine([FromBody] UpdateAgencyProfileCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Agency updated successfully");
    }

    [HttpGet("me")]
    [ProducesResponseType(typeof(ApiResponse<AgencyDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMine()
    {
        var agency = await Messages.Dispatch(new GetMyAgencyQuery());

        return agency == null
            ? NotFoundResponse("Agency profile not found")
            : Success(agency, "Agency retrieved successfully");
    }
}
