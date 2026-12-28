using System.Net;
using IntegrationTests.Infrastructure;
using LoadTest.Api.Controllers;
using LoadTest.Api.Services;
using Sync.Api.Controllers;
using Sync.Api.Data;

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

    // @BR-admin-load-test-019
    [Test]
    public async Task A_running_test_goes_on_after_a_restart()
    {
        var started = await StartAsync(100, 5);
        _platform.LoadGenerator.Report(sent: 100);
        await WaitForAsync(t => t.Sent == 100);

        await _platform.RestartLoadTestApiAsync();
        _api = _platform.LoadTests(_api.Token);
        _platform.LoadGenerator.Report(sent: 200);

        var test = await WaitForAsync(t => t.Sent == 200);
        Assert.That(test.Id, Is.EqualTo(started.Id));
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Running));
    }

    // @BR-admin-load-test-018
    [Test]
    public async Task A_test_can_be_stopped_while_it_prepares()
    {
        var started = await StartAsync(100, 5);

        await _api.PostAsync<LoadTestRecord>($"api/load-tests/{started.Id}/stop", new { });

        var test = await WaitForAsync(t => !t.IsActive);
        Assert.That(test.Status, Is.EqualTo(LoadTestStatus.Stopped));
        Assert.That(test.Sent, Is.Zero);
    }

    // @BR-admin-load-test-023 — LoadTest was down when the load generator crashed, and came back much later.
    [Test]
    public async Task A_crash_noticed_late_keeps_its_own_time_and_reason()
    {
        var started = await StartAsync(100, 5);
        var store = (LoadTestStore)_platform.LoadTestApi.Services.GetService(typeof(LoadTestStore))!;
        var begin = DateTime.UtcNow.AddHours(-1);
        store.Update(started with { StartedAt = begin });
        _platform.LoadGenerator.End(137, problem: "The load generator ran out of memory.", endedAt: begin.AddMinutes(2));

        var test = await WaitForAsync(t => !t.IsActive);
        Assert.That(test.Reason, Is.EqualTo("The load generator ran out of memory."));
        Assert.That(test.EndedAt, Is.EqualTo(begin.AddMinutes(2)).Within(TimeSpan.FromSeconds(1)));
    }

    [Test]
    public async Task A_result_that_cannot_be_read_does_not_stop_the_service()
    {
        await StartAsync(100, 1);
        _platform.LoadGenerator.End(0, Result);
        await WaitForAsync(t => !t.IsActive);
        File.WriteAllText(Path.Combine(_platform.LoadTestData, "99.json"), "");

        await _platform.RestartLoadTestApiAsync();
        _api = _platform.LoadTests(_api.Token);

        Assert.That((await LatestAsync()).Id, Is.EqualTo(1));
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

    // @BR-admin-load-test-026
    [Test]
    public async Task The_result_says_whether_a_sync_ran()
    {
        var sync = _platform.SyncService(_api.Token);
        await sync.PostAsync<SyncRun>("api/sync/run", new { });
        await Task.Delay(50);

        Assert.That(await RunAsync(() => Task.CompletedTask), Is.EqualTo(SyncRan.No), "only a sync before the test");
        Assert.That(await RunAsync(() => sync.PostAsync<SyncRun>("api/sync/run", new { })), Is.EqualTo(SyncRan.Yes));

        await _platform.SyncApi.DisposeAsync();
        Assert.That(await RunAsync(() => Task.CompletedTask), Is.EqualTo(SyncRan.Unknown));

        async Task<SyncRan> RunAsync(Func<Task> during)
        {
            await StartAsync(100, 1);
            await during();
            _platform.LoadGenerator.End(0, Result);
            return (await WaitForAsync(t => !t.IsActive)).SyncRan;
        }
    }

    // @BR-admin-load-test-026 — the test runs from minute 10 to minute 11.
    [TestCase("8-9", SyncRan.No)]
    [TestCase("12-13", SyncRan.No)]
    [TestCase("9-10.5", SyncRan.Yes)]
    [TestCase("10.5-12", SyncRan.Yes)]
    [TestCase("9-12", SyncRan.Yes)]
    [TestCase("10.5-", SyncRan.Yes)]
    [TestCase("9-", SyncRan.Unknown)] // Still busy, or stuck since Sync was restarted (known problem 15).
    [TestCase("2-,8-9", SyncRan.No)] // Stuck: a later sync ran since.
    [TestCase("", SyncRan.No)]
    public void A_sync_counts_when_it_overlaps_the_test(string syncs, SyncRan expected)
    {
        var zero = new DateTime(2026, 12, 28, 8, 0, 0, DateTimeKind.Utc);
        DateTime At(string minute) => zero.AddMinutes(double.Parse(minute, System.Globalization.CultureInfo.InvariantCulture));
        var runs = syncs.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Split('-'))
            .Select(s => new SyncRunInfo(At(s[0]), s[1] == "" ? null : At(s[1])))
            .ToList();

        Assert.That(SyncCheck.Judge(runs, At("10"), At("11")), Is.EqualTo(expected));
    }

    // @BR-admin-load-test-021
    [Test]
    public async Task The_scheduled_sync_keeps_running_during_a_test()
    {
        await using var platform = new TestPlatform(syncInterval: "00:00:01");
        var token = await platform.LoginAsAdminAsync();
        var api = platform.LoadTests(token);
        var sync = platform.SyncService(token);
        await LoadTestModeTests.SwitchAsync(api, true);
        await sync.GetAsync<SyncStatusDto>("api/sync"); // Starts the Sync service, and with it the schedule.

        await api.PostAsync<LoadTestRecord>("api/load-tests", new { targetRate = 100, durationMinutes = 1 });
        var before = (await sync.GetAsync<SyncStatusDto>("api/sync")).Data.RecentRuns.Count;

        Assert.That(
            async () => (await sync.GetAsync<SyncStatusDto>("api/sync")).Data.RecentRuns.Count(r => r.Trigger == SyncTrigger.Schedule),
            Is.GreaterThan(before).After(10_000, 100));
        Assert.That((await api.GetAsync<OverviewDto>("api/load-tests")).Data.Tests[0].IsActive, Is.True);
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
