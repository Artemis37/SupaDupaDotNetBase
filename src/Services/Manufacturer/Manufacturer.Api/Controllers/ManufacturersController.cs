using Manufacturer.Application.Commands;
using Manufacturer.Application.Dtos;
using Manufacturer.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

[Route("api/manufacturers")]
[Authorize(Roles = Roles.Manufacturer)]
public class ManufacturersController : ApiControllerBase
{
    /// <summary>Creates the profile of the calling manufacturer account.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateManufacturerProfileCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Manufacturer created successfully");
    }

    /// <summary>Corrects the calling manufacturer's profile.</summary>
    [HttpPut("me")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateMine([FromBody] UpdateManufacturerProfileCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Manufacturer updated successfully");
    }

    [HttpGet("me")]
    [ProducesResponseType(typeof(ApiResponse<ManufacturerDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMine()
    {
        var manufacturer = await Messages.Dispatch(new GetMyManufacturerQuery());

        return manufacturer == null
            ? NotFoundResponse("Manufacturer profile not found")
            : Success(manufacturer, "Manufacturer retrieved successfully");
    }
}
