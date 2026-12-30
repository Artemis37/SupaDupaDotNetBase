using Agency.Application.Commands;
using Agency.Application.Dtos;
using Agency.Application.Queries;
using Agency.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Agency.Api.Controllers;

[Route("api/inventory")]
[Authorize(Roles = Roles.Agency)]
public class InventoryController : ApiControllerBase
{
    /// <summary>The agency's imported vehicles (served from the agency's own database).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<InventoryItemDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] ImportedVehicleStatus? status,
        [FromQuery] string? searchText,
        [FromQuery] List<int>? ids,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await Messages.Dispatch(new GetInventoryQuery
        {
            Status = status,
            SearchText = searchText,
            Ids = ids,
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        return Success(result, "Inventory retrieved successfully");
    }

    /// <summary>Holds an in-stock vehicle for an order. Called by the Sales service.</summary>
    [HttpPost("{id:int}/reserve")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Reserve([FromRoute] int id, [FromBody] ReserveVehicleRequest request)
    {
        var result = await Messages.Dispatch(new ReserveVehicleCommand { ImportedVehicleId = id, OrderId = request.OrderId });
        return FromResult(result, "Vehicle reserved successfully");
    }

    /// <summary>Sells an in-stock vehicle to a customer and records the sale transaction.</summary>
    // @ADR-platform-ui-006
    // Kept as it is: the Sales service and the load tests call it with the agency's login.
    [HttpPost("{id:int}/sell")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Sell([FromRoute] int id, [FromBody] SellVehicleRequest request)
    {
        var result = await Messages.Dispatch(new SellVehicleCommand
        {
            ImportedVehicleId = id,
            CustomerId = request.CustomerId,
            SalePrice = request.SalePrice,
            OrderId = request.OrderId
        });

        return FromResult(result, "Vehicle sold successfully");
    }
}
