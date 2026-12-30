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

    /// <summary>Renames or retypes a model.</summary>
    [HttpPut("{modelId:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update([FromRoute] int modelId, [FromBody] UpdateVehicleModelRequest request)
    {
        var result = await Messages.Dispatch(new UpdateVehicleModelCommand
        {
            Id = modelId,
            Name = request.Name,
            Type = request.Type!.Value
        });

        return FromResult(result, "Model updated successfully");
    }

    /// <summary>Removes a model that has no variants.</summary>
    [HttpDelete("{modelId:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete([FromRoute] int modelId)
    {
        var result = await Messages.Dispatch(new DeleteVehicleModelCommand { Id = modelId });
        return FromResult(result, "Model deleted successfully");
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

    /// <summary>Corrects the name or price of a variant.</summary>
    [HttpPut("{modelId:int}/variants/{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateVariant([FromRoute] int modelId, [FromRoute] int id, [FromBody] UpdateVehicleVariantRequest request)
    {
        var result = await Messages.Dispatch(new UpdateVehicleVariantCommand
        {
            ModelId = modelId,
            Id = id,
            Name = request.Name,
            Price = request.Price
        });

        return FromResult(result, "Variant updated successfully");
    }

    /// <summary>Removes a variant that has no vehicles.</summary>
    [HttpDelete("{modelId:int}/variants/{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> DeleteVariant([FromRoute] int modelId, [FromRoute] int id)
    {
        var result = await Messages.Dispatch(new DeleteVehicleVariantCommand { ModelId = modelId, Id = id });
        return FromResult(result, "Variant deleted successfully");
    }
}
