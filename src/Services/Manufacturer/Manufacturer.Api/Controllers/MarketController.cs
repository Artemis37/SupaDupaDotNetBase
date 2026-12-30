using Manufacturer.Application.Queries;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Market;
using Shared.Application.Models;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

// @BR-dashboard-001 @BR-dashboard-012
/// <summary>Figures about all manufacturers, for the dashboard. Open to any authenticated account, and the same for each.</summary>
[Route("api/market")]
public class MarketController : ApiControllerBase
{
    /// <summary>The manufacturers that sold the most vehicles to agencies, and the total of all. Without a month it is the whole year, and without a year all time (UTC).</summary>
    [HttpGet("sales")]
    [ProducesResponseType(typeof(ApiResponse<SalesFigures>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSales([FromQuery] int? year, [FromQuery] int? month)
    {
        var period = SalesPeriod.Create(year, month, DateTime.UtcNow);
        if (period.IsFailure)
        {
            return Failure(period.Error);
        }

        var figures = await Messages.Dispatch(new GetMarketSalesQuery { Period = period.Value });
        return Success(figures, "Sales retrieved successfully");
    }

    /// <summary>The manufacturers with the most vehicles in stock now.</summary>
    [HttpGet("stock")]
    [ProducesResponseType(typeof(ApiResponse<List<CompanyStock>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStock()
    {
        return Success(await Messages.Dispatch(new GetMarketStockQuery()), "Stock retrieved successfully");
    }
}
