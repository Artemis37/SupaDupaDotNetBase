using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sales.Api.Data;
using Sales.Api.Services;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Sales.Api.Controllers;

public class CreateOrderRequest
{
    /// <summary>Stock id of the vehicle in the Agency service.</summary>
    public int ImportedVehicleId { get; set; }

    public int CustomerId { get; set; }

    [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "Amount must be greater than 0")]
    public decimal Amount { get; set; }
}

[Route("api/orders")]
[Authorize(Roles = Roles.Agency)]
public class OrdersController : ApiControllerBase
{
    private readonly SaleProcess _saleProcess;
    private readonly SalesDbContext _db;
    private readonly ICurrentUser _currentUser;

    public OrdersController(SaleProcess saleProcess, SalesDbContext db, ICurrentUser currentUser)
    {
        _saleProcess = saleProcess;
        _db = db;
        _currentUser = currentUser;
    }

    /// <summary>Runs a whole sale and answers when it has ended. A failed sale is also a 200: check the order's status.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<Order>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] CreateOrderRequest request)
    {
        var order = new Order
        {
            AgencyId = _currentUser.TenantId!.Value,
            ImportedVehicleId = request.ImportedVehicleId,
            CustomerId = request.CustomerId,
            Amount = request.Amount
        };
        await _saleProcess.RunAsync(order);

        return Success(order, $"Order {order.Status.ToString().ToLowerInvariant()}");
    }

    /// <summary>The agency's orders, newest first.</summary>
    // @BR-platform-ui-015
    // @ADR-platform-ui-003
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<Order>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAll(
        [FromQuery] OrderStatus? status,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "PageNumber must be at least 1")] int pageNumber = 1,
        [FromQuery, Range(1, 100, ErrorMessage = "PageSize must be between 1 and 100")] int pageSize = 10)
    {
        var query = _db.Orders.AsNoTracking().Where(o => o.AgencyId == _currentUser.TenantId);

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(o => o.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Success(
            new PagedResult<Order> { Items = items, TotalCount = totalCount, PageNumber = pageNumber, PageSize = pageSize },
            "Orders retrieved successfully");
    }
}
