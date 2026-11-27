using Manufacturer.Application.Commands;
using Manufacturer.Application.Dtos;
using Manufacturer.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

[Route("api/buy-requests")]
public class BuyRequestsController : ApiControllerBase
{
    /// <summary>
    /// An agency buys vehicles: either <c>{ "variantId": 1, "quantity": 2 }</c> or <c>{ "vehicleIds": [10, 11] }</c>.
    /// Accepted immediately when enough vehicles are available; the bought vehicles are marked Sold.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = Roles.Agency)]
    [ProducesResponseType(typeof(ApiResponse<BuyRequestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateBuyRequestCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Buy request accepted");
    }

    /// <summary>Buy requests received by the calling manufacturer.</summary>
    [HttpGet]
    [Authorize(Roles = Roles.Manufacturer)]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<BuyRequestDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10)
    {
        var result = await Messages.Dispatch(new GetBuyRequestsQuery
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        return Success(result, "Buy requests retrieved successfully");
    }
}
