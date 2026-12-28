using LoadTest.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace LoadTest.Api.Controllers;

public class OverviewDto
{
    public required LoadTestMode Mode { get; set; }
    /// <summary>Newest first, the running one included.</summary>
    public required IReadOnlyList<LoadTestRecord> Tests { get; set; }
}

// @BR-admin-load-test-001
[Route("api/load-tests")]
[Authorize(Roles = Roles.Admin)]
public class LoadTestsController : ApiControllerBase
{
    private readonly ModeSwitch _mode;
    private readonly LoadTestStore _store;

    public LoadTestsController(ModeSwitch mode, LoadTestStore store)
    {
        _mode = mode;
        _store = store;
    }

    /// <summary>Everything the Lab page shows. Polled every 2 seconds.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<OverviewDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get() =>
        Success(new OverviewDto { Mode = await _mode.GetAsync(), Tests = _store.All }, "Load tests retrieved successfully");
}
