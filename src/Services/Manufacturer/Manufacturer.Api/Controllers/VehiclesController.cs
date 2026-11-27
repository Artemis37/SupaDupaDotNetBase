using Manufacturer.Application.Commands;
using Manufacturer.Application.Dtos;
using Manufacturer.Application.Queries;
using Manufacturer.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

[Route("api/vehicles")]
[Authorize(Roles = Roles.Manufacturer)]
public class VehiclesController : ApiControllerBase
{
    /// <summary>Adds a vehicle unit to a variant's stock. Returns the new vehicle id.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateVehicleCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Vehicle created successfully");
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<VehicleDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? variantId,
        [FromQuery] VehicleStatus? status,
        [FromQuery] string? searchText,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await Messages.Dispatch(new GetVehiclesQuery
        {
            VariantId = variantId,
            Status = status,
            SearchText = searchText,
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        return Success(result, "Vehicles retrieved successfully");
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateVehicleRequest request)
    {
        var result = await Messages.Dispatch(new UpdateVehicleCommand
        {
            Id = id,
            Vin = request.Vin,
            Color = request.Color
        });

        return FromResult(result, "Vehicle updated successfully");
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete([FromRoute] int id)
    {
        var result = await Messages.Dispatch(new DeleteVehicleCommand { Id = id });
        return FromResult(result, "Vehicle deleted successfully");
    }
}
