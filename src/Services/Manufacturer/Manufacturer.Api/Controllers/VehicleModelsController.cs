using Manufacturer.Application.Commands;
using Manufacturer.Application.Dtos;
using Manufacturer.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Manufacturer.Api.Controllers;

[Route("api/models")]
[Authorize(Roles = Roles.Manufacturer)]
public class VehicleModelsController : ApiControllerBase
{
    /// <summary>The calling manufacturer's models, with variants and available stock per variant.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<VehicleModelDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll()
    {
        var models = await Messages.Dispatch(new GetVehicleModelsQuery());
        return Success(models, "Models retrieved successfully");
    }

    /// <summary>Creates a model. Returns the new model id.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateVehicleModelCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Model created successfully");
    }

    /// <summary>Adds a variant (kind) to a model. Returns the new variant id.</summary>
    [HttpPost("{modelId:int}/variants")]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateVariant([FromRoute] int modelId, [FromBody] CreateVehicleVariantRequest request)
    {
        var result = await Messages.Dispatch(new CreateVehicleVariantCommand
        {
            ModelId = modelId,
            Name = request.Name,
            Price = request.Price
        });

        return FromResult(result, "Variant created successfully");
    }
}
