using System.Net;
using IntegrationTests.Infrastructure;
using LoadTest.Api.Controllers;
using LoadTest.Api.Services;

namespace IntegrationTests;

[TestFixture]
public class LoadTestTests
{
    private static readonly GeneratorResult Result = new(6_000, 40, 200, [new("inventory", 12.5, 30), new("sell", null, null)]);

    private TestPlatform _platform = null!;
    private ApiClient _api = null!;

    [SetUp]
    public async Task SetUp()
    {
        _platform = new TestPlatform();
        _api = _platform.LoadTests(await _platform.LoginAsAdminAsync());
        await LoadTestModeTests.SwitchAsync(_api, true);
    }

    [TearDown]
    public async Task TearDown() => await _platform.DisposeAsync();

    // @BR-admin-load-test-017, @BR-admin-load-test-019, @BR-admin-load-test-020
    [Test]
    public async Task A_running_test_shows_live_numbers_and_goes_on_when_requests_fail()
    {
        var started = await StartAsync(200, 5);
        Assert.That(started.Status, Is.EqualTo(LoadTestStatus.Preparing));

        _platform.LoadGenerator.Report(sent: 100);
        await WaitForAsync(t => t.Sent == 100);
        await Task.Delay(300);
        _platform.LoadGenerator.Report(sent: 150, failed: 50, droppedIterations: 100);

        var test = await WaitForAsync(t => t.Sent == 150);
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Running));
        Assert.That(test.TargetRate, Is.EqualTo(200));
        Assert.That(test.ReachedRate, Is.GreaterThan(0).And.LessThan(200));
        Assert.That(test.ElapsedSeconds, Is.GreaterThan(0));
        Assert.That(test.Failed, Is.EqualTo(50));
        Assert.That(test.Dropped, Is.EqualTo(124), "100 iterations are about 124 requests");
    }

    // @BR-admin-load-test-022, @BR-admin-load-test-024, @BR-admin-load-test-025
    [TestCase(0)]
    [TestCase(99)]
    public async Task A_test_that_ran_to_the_end_is_completed_with_its_results(int exitCode)
    {
        await StartAsync(100, 1);
        _platform.LoadGenerator.End(exitCode, Result);

        var test = await WaitForAsync(t => !t.IsActive);
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Completed));
        Assert.That(test.Sent, Is.EqualTo(6_000));
        Assert.That(test.ReachedRate, Is.EqualTo(100));
        Assert.That(test.Failed, Is.EqualTo(40));
        Assert.That(test.Dropped, Is.EqualTo(248));
        Assert.That(test.ResponseTimes, Is.EqualTo(Result.ResponseTimes));

        await _api.PutAsync<object>("api/load-test-mode/limits", new { limits = new[] { new { name = "agency", cpus = 2, memoryMb = 512 } } });
        Assert.That((await LatestAsync()).Limits.Single(l => l.Name == "agency").Cpus, Is.EqualTo(1), "the limits it ran with");
    }

    // @BR-admin-load-test-018
    [Test]
    public async Task A_stopped_test_keeps_its_results()
    {
        var started = await StartAsync(100, 10);
        _platform.LoadGenerator.Report(sent: 500);
        await WaitForAsync(t => t.Sent == 500);

        var stop = await _api.PostAsync<LoadTestRecord>($"api/load-tests/{started.Id}/stop", new { });
        Assert.That(stop.StatusCode, Is.EqualTo(HttpStatusCode.Accepted), stop.Message);

        var test = await WaitForAsync(t => !t.IsActive);
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Stopped));
        Assert.That(test.Sent, Is.EqualTo(500));
    }

    // @BR-admin-load-test-018
    [Test]
    public async Task A_load_generator_that_ignores_the_stop_is_stopped_by_force()
    {
        _platform.LoadGenerator.IgnoresStop = true;
        var started = await StartAsync(100, 10);
        _platform.LoadGenerator.Report(sent: 500);
        await WaitForAsync(t => t.Sent == 500);

        await _api.PostAsync<LoadTestRecord>($"api/load-tests/{started.Id}/stop", new { });

        var test = await WaitForAsync(t => !t.IsActive);
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Stopped));
        Assert.That(test.Sent, Is.EqualTo(500));
        Assert.That(_platform.LoadGenerator.ForcedStops, Is.GreaterThan(0));
    }

    // @BR-admin-load-test-023
    [Test]
    public async Task A_load_generator_that_never_ends_fails_the_test()
    {
        _platform.LoadGenerator.IgnoresStop = true;
        var started = await StartAsync(100, 1);
        var store = (LoadTestStore)_platform.LoadTestApi.Services.GetService(typeof(LoadTestStore))!;
        store.Update(started with { StartedAt = DateTime.UtcNow.AddMinutes(-10) });

        var test = await WaitForAsync(t => !t.IsActive);
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Failed));
        Assert.That(test.Reason, Does.Contain("did not end in time"));
    }

    // @BR-admin-load-test-018
    [Test]
    public async Task Stopping_a_test_that_just_ended_leaves_it_completed()
    {
        var started = await StartAsync(100, 1);
        _platform.LoadGenerator.End(0, Result);
        await WaitForAsync(t => !t.IsActive);

        await _api.PostAsync<LoadTestRecord>($"api/load-tests/{started.Id}/stop", new { });

        Assert.That((await LatestAsync()).Status, Is.EqualTo(LoadTestStatus.Completed));
        Assert.That((await _api.PostAsync<object>("api/load-tests/999/stop", new { })).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // @BR-admin-load-test-023, @BR-admin-load-test-015
    [Test]
    public async Task A_crashed_load_generator_fails_the_test_and_does_not_block_the_next()
    {
        await StartAsync(100, 5);
        _platform.LoadGenerator.Report(sent: 70);
        await WaitForAsync(t => t.Sent == 70);
        _platform.LoadGenerator.End(137, problem: "The load generator ran out of memory.");

        var test = await WaitForAsync(t => !t.IsActive);
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Failed));
        Assert.That(test.Reason, Is.EqualTo("The load generator ran out of memory."));
        Assert.That(test.Sent, Is.EqualTo(70), "the last live numbers are kept");

        await StartAsync(100, 5);
    }

    // @BR-admin-load-test-023
    [Test]
    public async Task A_test_without_a_load_generator_after_a_restart_is_failed()
    {
        await StartAsync(100, 5);
        _platform.LoadGenerator.State = null;
        await _platform.RestartLoadTestApiAsync();
        _api = _platform.LoadTests(_api.Token);

        Assert.That((await WaitForAsync(t => !t.IsActive)).Status, Is.EqualTo(LoadTestStatus.Failed));
    }

    [Test]
    public async Task A_load_generator_that_cannot_start_fails_the_test()
    {
        _platform.LoadGenerator.FailStartWith = "Docker: No such image: grafana/k6:2.4.0";

        var test = await StartAsync(100, 5);

        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Failed));
        Assert.That(test.Reason, Does.Contain("No such image"));
    }

    // @BR-admin-load-test-015
    [Test]
    public async Task Two_starts_at_the_same_moment_run_one_test()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PostStartAsync(100, 5)));

        Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.Accepted), Is.EqualTo(1));
        Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.Conflict), Is.EqualTo(4));
        Assert.That(_platform.LoadGenerator.Starts, Is.EqualTo(1));
    }

    // @BR-admin-load-test-011
    [Test]
    public async Task A_test_does_not_start_while_load_test_mode_is_off()
    {
        await LoadTestModeTests.SwitchAsync(_api, false);
        await AssertRefusedAsync("off");
    }

    // @BR-admin-load-test-012
    [Test]
    public async Task A_test_does_not_start_when_an_api_is_down()
    {
        _platform.Stacks.SilentIs("manufacturer");
        await AssertRefusedAsync("Manufacturer");

        // Sales gets no requests, so it doesn't matter.
        _platform.Stacks.SilentIs("sales");
        await StartAsync(100, 1);
    }

    // @BR-admin-load-test-013, @BR-admin-load-test-014
    [TestCase(1, 1, true)]
    [TestCase(1000, 60, true)]
    [TestCase(0, 5, false)]
    [TestCase(1001, 5, false)]
    [TestCase(100, 0, false)]
    [TestCase(100, 61, false)]
    public async Task Rate_and_duration_have_a_range(int rate, int minutes, bool accepted)
    {
        var response = await PostStartAsync(rate, minutes);

        Assert.That(response.StatusCode, Is.EqualTo(accepted ? HttpStatusCode.Accepted : HttpStatusCode.BadRequest));
        if (!accepted)
        {
            Assert.That(response.Body!.ValidationErrors!.Values.SelectMany(v => v).Single(), Does.Contain("between 1 and"));
        }
    }

    // @BR-admin-load-test-027
    [Test]
    public async Task The_latest_10_results_are_kept()
    {
        for (var i = 1; i <= 11; i++)
        {
            await StartAsync(i, 1);
            _platform.LoadGenerator.End(0, Result);
            await WaitForAsync(t => !t.IsActive);
        }

        await _platform.RestartLoadTestApiAsync();
        _api = _platform.LoadTests(_api.Token);
        var tests = (await _api.GetAsync<OverviewDto>("api/load-tests")).Data.Tests;
        Assert.That(tests.Select(t => t.TargetRate), Is.EqualTo(Enumerable.Range(2, 10).Reverse()));
    }

    // @BR-admin-load-test-025
    [Test]
    public void Reads_the_numbers_of_k6()
    {
        const string metrics = """
            {"data":[
              {"type":"metrics","id":"http_reqs","attributes":{"type":"counter","sample":{"count":1021,"rate":100}}},
              {"type":"metrics","id":"http_reqs{scenario:stress}","attributes":{"type":"counter","sample":{"count":1000,"rate":98}}},
              {"type":"metrics","id":"http_req_failed{scenario:stress}","attributes":{"type":"rate","sample":{"rate":0.04}}},
              {"type":"metrics","id":"dropped_iterations","attributes":{"type":"counter","sample":{"count":7,"rate":1}}}]}
            """;
        Assert.That(K6Container.ParseLive(metrics), Is.EqualTo(new LiveNumbers(1000, 40, 7)));
        Assert.That(K6Container.ParseLive("""{"data":[]}"""), Is.Null);

        var result = K6Container.ParseResult("some text\n{\"sent\":5,\"failed\":1,\"droppedIterations\":0,\"responseTimes\":[{\"kind\":\"sell\",\"p95Ms\":null,\"p99Ms\":null}]}\n");
        Assert.That(result!.Sent, Is.EqualTo(5));
        Assert.That(result.ResponseTimes, Is.EqualTo(new[] { new ResponseTime("sell", null, null) }));
        Assert.That(K6Container.ParseResult("panic"), Is.Null);
    }

    private Task<ApiResult<LoadTestRecord>> PostStartAsync(int targetRate, int durationMinutes) =>
        _api.PostAsync<LoadTestRecord>("api/load-tests", new { targetRate, durationMinutes });

    private async Task<LoadTestRecord> StartAsync(int targetRate, int durationMinutes)
    {
        var response = await PostStartAsync(targetRate, durationMinutes);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted), response.Message);
        return response.Data;
    }

    private async Task AssertRefusedAsync(string reason)
    {
        var response = await PostStartAsync(100, 5);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(response.Message, Does.Contain(reason));
        Assert.That(_platform.LoadGenerator.Starts, Is.Zero);
    }

    private async Task<LoadTestRecord> LatestAsync() => (await _api.GetAsync<OverviewDto>("api/load-tests")).Data.Tests[0];

    private async Task<LoadTestRecord> WaitForAsync(Func<LoadTestRecord, bool> condition)
    {
        Assert.That(async () => condition(await LatestAsync()), Is.True.After(10_000, 20));
        return await LatestAsync();
    }
}
