using Agency.Application.Dtos;
using Agency.Application.Queries;
using Agency.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Agency.Api.Controllers;

[Route("api/transactions")]
[Authorize(Roles = Roles.Agency)]
public class TransactionsController : ApiControllerBase
{
    /// <summary>Import and sale transactions of the agency's vehicles, newest first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<TransactionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] TransactionType? type,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await Messages.Dispatch(new GetTransactionsQuery
        {
            Type = type,
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        return Success(result, "Transactions retrieved successfully");
    }
}
