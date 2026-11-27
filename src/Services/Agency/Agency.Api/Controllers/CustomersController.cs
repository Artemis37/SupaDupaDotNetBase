using Agency.Application.Commands;
using Agency.Application.Dtos;
using Agency.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Agency.Api.Controllers;

[Route("api/customers")]
[Authorize(Roles = Roles.Agency)]
public class CustomersController : ApiControllerBase
{
    /// <summary>Adds a customer. Returns the new customer id.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateCustomerCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Customer created successfully");
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<CustomerDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? searchText,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await Messages.Dispatch(new GetCustomersQuery
        {
            SearchText = searchText,
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        return Success(result, "Customers retrieved successfully");
    }
}
