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
        [FromQuery] List<int>? ids,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await Messages.Dispatch(new GetCustomersQuery
        {
            SearchText = searchText,
            Ids = ids,
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        return Success(result, "Customers retrieved successfully");
    }

    /// <summary>Corrects a customer.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateCustomerRequest request)
    {
        var result = await Messages.Dispatch(new UpdateCustomerCommand
        {
            Id = id,
            FullName = request.FullName,
            Email = request.Email,
            PhoneNumber = request.PhoneNumber
        });

        return FromResult(result, "Customer updated successfully");
    }

    /// <summary>Removes a customer who has bought nothing.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete([FromRoute] int id)
    {
        var result = await Messages.Dispatch(new DeleteCustomerCommand { Id = id });
        return FromResult(result, "Customer deleted successfully");
    }
}
