using Identity.Api.Security;
using Identity.Application.Commands;
using Identity.Application.Dtos;
using Identity.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Web.Controllers;

namespace Identity.Api.Controllers;

/// <summary>
/// The admin accounts. Needs the Lab password instead of a login, so that a new system can get its first admin.
/// The admin from the settings is in the list, without an id, and can't be changed here.
/// </summary>
[Route("api/admin-accounts")]
[AllowAnonymous]
[RequireLabPassword]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public class AdminAccountsController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<AdminAccountDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll()
    {
        return Success(await Messages.Dispatch(new GetAdminAccountsQuery()), "Admin accounts retrieved successfully");
    }

    /// <summary>Adds an admin account. Returns its id.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateAdminAccountCommand command)
    {
        return FromResult(await Messages.Dispatch(command), "Admin account created successfully");
    }

    /// <summary>Changes the username, and the password when there is a new one.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateAdminAccountRequest request)
    {
        var result = await Messages.Dispatch(new UpdateAdminAccountCommand
        {
            Id = id,
            Username = request.Username,
            Password = request.Password
        });

        return FromResult(result, "Admin account updated successfully");
    }

    /// <summary>Deletes an admin account. A token it already has keeps working until it expires.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete([FromRoute] int id)
    {
        return FromResult(await Messages.Dispatch(new DeleteAdminAccountCommand { Id = id }), "Admin account deleted successfully");
    }
}
