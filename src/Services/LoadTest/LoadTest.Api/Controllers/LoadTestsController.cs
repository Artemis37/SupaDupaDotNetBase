using System.ComponentModel.DataAnnotations;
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

public class StartLoadTestRequest
{
    /// <summary>Requests per second.</summary>
    // @BR-admin-load-test-013
    [Range(1, 1000)]
    public int TargetRate { get; set; }

    // @BR-admin-load-test-014
    [Range(1, 60)]
    public int DurationMinutes { get; set; }
}

// @BR-admin-load-test-001
[Route("api/load-tests")]
[Authorize(Roles = Roles.Admin)]
public class LoadTestsController : ApiControllerBase
{
    private readonly ModeSwitch _mode;
    private readonly LoadTestStore _store;
    private readonly LoadTestRunner _runner;

    public LoadTestsController(ModeSwitch mode, LoadTestStore store, LoadTestRunner runner)
    {
        _mode = mode;
        _store = store;
        _runner = runner;
    }

    /// <summary>Everything the Lab page shows. Polled every 2 seconds.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<OverviewDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get() =>
        Success(new OverviewDto { Mode = await _mode.GetAsync(), Tests = _store.All }, "Load tests retrieved successfully");

    /// <summary>Starts a load test and answers at once. It goes on without the page.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<LoadTestRecord>), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Start([FromBody] StartLoadTestRequest request)
    {
        var test = await _runner.StartAsync(request.TargetRate, request.DurationMinutes);
        return Accepted(ApiResponse<LoadTestRecord>.SuccessResponse(test, $"Load test {test.Id} started"));
    }

    /// <summary>Stops a running load test. One that has already ended stays as it is.</summary>
    [HttpPost("{id:int}/stop")]
    [ProducesResponseType(typeof(ApiResponse<LoadTestRecord>), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Stop(int id)
    {
        var test = await _runner.StopAsync(id);
        return Accepted(ApiResponse<LoadTestRecord>.SuccessResponse(test, $"Load test {test.Id} is stopping"));
    }
}
