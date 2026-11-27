using Manufacturer.Application.Dtos;
using Manufacturer.Application.Queries;
using Manufacturer.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

/// <summary>
/// Variants of every manufacturer that currently have vehicles available for export.
/// Open to any authenticated account (agencies browse it before buying).
/// </summary>
[Route("api/catalog")]
public class CatalogController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<CatalogItemDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        [FromQuery] string? searchText,
        [FromQuery] VehicleType? type,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await Messages.Dispatch(new GetCatalogQuery
        {
            SearchText = searchText,
            Type = type,
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        return Success(result, "Catalog retrieved successfully");
    }
}
