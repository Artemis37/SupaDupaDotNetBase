using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Constants;
using Shared.Application.Infrastructure;
using Shared.Application.Models;

namespace Shared.Web.Controllers;

/// <summary>
/// Base controller: dispatches through <see cref="Messages"/> and wraps every response in <see cref="ApiResponse{T}"/>.
/// </summary>
[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected Messages Messages => HttpContext.RequestServices.GetRequiredService<Messages>();

    protected IActionResult FromResult(Result result, string successMessage)
    {
        return result.IsSuccess
            ? Ok(ApiResponse<object>.SuccessResponse(true, successMessage))
            : Failure(result.Error);
    }

    protected IActionResult FromResult<T>(Result<T> result, string successMessage)
    {
        return result.IsSuccess
            ? Ok(ApiResponse<T>.SuccessResponse(result.Value, successMessage))
            : Failure(result.Error);
    }

    protected IActionResult Success<T>(T data, string message)
    {
        return Ok(ApiResponse<T>.SuccessResponse(data, message));
    }

    protected IActionResult NotFoundResponse(string message)
    {
        return NotFound(ApiResponse<object>.ErrorResponse(message, ErrorCodes.ENTITY_NOT_FOUND));
    }

    protected IActionResult Failure(string error)
    {
        return BadRequest(ApiResponse<object>.ErrorResponse(error, ErrorCodes.BUSINESS_LOGIC_ERROR));
    }
}
