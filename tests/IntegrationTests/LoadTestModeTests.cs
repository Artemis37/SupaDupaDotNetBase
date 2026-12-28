using System.Net;
using IntegrationTests.Infrastructure;
using LoadTest.Api.Controllers;
using LoadTest.Api.Services;

namespace IntegrationTests;

[TestFixture]
public class LoadTestModeTests
{
    // @BR-admin-load-test-001
    [Test]
    public async Task Only_the_admin_sees_or_controls_load_tests()
    {
        await using var platform = new TestPlatform();
        var agency = platform.LoadTests((await platform.CreateAgencyAsync()).Token);

        Assert.That((await agency.GetAsync<OverviewDto>("api/load-tests")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await agency.PutAsync<object>("api/load-test-mode", new { enabled = true })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await agency.PutAsync<object>("api/load-test-mode/limits", Limit("agency", 2, 512))).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await agency.PostAsync<object>("api/load-tests", new { targetRate = 10, durationMinutes = 1 })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await agency.PostAsync<object>("api/load-tests/1/stop", new { })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await platform.LoadTests().GetAsync<OverviewDto>("api/load-tests")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(platform.Stacks.Changes, Is.Zero);
        Assert.That(platform.LoadGenerator.Starts, Is.Zero);
    }

    // @BR-admin-load-test-002, @BR-admin-load-test-003, @BR-admin-load-test-009
    [Test]
    public async Task Load_test_mode_goes_on_and_stays_on_until_it_is_turned_off()
    {
        await using var platform = new TestPlatform();
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());
        var normal = await GetModeAsync(api);
        Assert.That(normal.State, Is.EqualTo(ModeState.Off));

        await SwitchAsync(api, true);
        Assert.That(LimitOf(await GetModeAsync(api), "agency"), Is.EqualTo(new HardwareLimit("agency", 1, 512)));

        await platform.RestartLoadTestApiAsync();
        api = platform.LoadTests(api.Token);
        Assert.That((await GetModeAsync(api)).State, Is.EqualTo(ModeState.On), "after LoadTest restarted");

        await SetLimitsAsync(api, Limit("sql-agency", 4, 3000));
        await SwitchAsync(api, false);
        Assert.That((await GetModeAsync(api)).Limits, Is.EqualTo(normal.Limits), "normal limits are back");
    }

    // @BR-admin-load-test-002
    [Test]
    public async Task Load_test_mode_does_not_count_as_on_when_an_api_stays_silent()
    {
        await using var platform = new TestPlatform();
        platform.Stacks.SilentIs("sales");
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());

        await api.PutAsync<object>("api/load-test-mode", new { enabled = true });

        var mode = await WaitForChangeAsync(api);
        Assert.That(mode.State, Is.EqualTo(ModeState.Incomplete));
        Assert.That(mode.Problem, Does.Contain("Sales"));

        await platform.RestartLoadTestApiAsync();
        api = platform.LoadTests(api.Token);
        Assert.That((await GetModeAsync(api)).State, Is.EqualTo(ModeState.Incomplete), "after LoadTest restarted");

        platform.Stacks.SilentIs();
        Assert.That((await GetModeAsync(api)).State, Is.EqualTo(ModeState.On), "it answers after all");
        Assert.That(platform.Stacks.Changes, Is.EqualTo(1), "without another restart");
    }

    // @BR-admin-load-test-002
    [Test]
    public async Task An_api_that_stays_silent_after_turning_off_is_named_but_the_mode_is_off()
    {
        await using var platform = new TestPlatform();
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());
        await SwitchAsync(api, true);
        platform.Stacks.SilentIs("sales");

        await api.PutAsync<object>("api/load-test-mode", new { enabled = false });

        var mode = await WaitForChangeAsync(api);
        Assert.That(mode.State, Is.EqualTo(ModeState.Off));
        Assert.That(mode.Problem, Does.Contain("Sales"));
        var limits = await api.PutAsync<object>("api/load-test-mode/limits", Limit("agency", 2, 512));
        Assert.That(limits.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), "changing a limit must not turn the mode on");
    }

    // @BR-admin-load-test-002
    [TestCase("agency", "Agency")]
    [TestCase("sql-agency", "Agency database")]
    public async Task Load_test_mode_does_not_count_as_on_when_a_container_stops(string name, string displayName)
    {
        await using var platform = new TestPlatform();
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());
        await SwitchAsync(api, true);

        platform.Stacks.Stop(name);

        var mode = await GetModeAsync(api);
        Assert.That(mode.State, Is.EqualTo(ModeState.Incomplete));
        Assert.That(mode.Problem, Does.Contain(displayName));
    }

    [Test]
    public async Task A_failed_change_shows_what_docker_said_and_who_is_down()
    {
        await using var platform = new TestPlatform();
        platform.Stacks.FailWith = "Docker: no such image";
        platform.Stacks.SilentIs("manufacturer");
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());

        await api.PutAsync<object>("api/load-test-mode", new { enabled = true });

        var mode = await WaitForChangeAsync(api);
        Assert.That(mode.State, Is.EqualTo(ModeState.Off), "no container changed");
        Assert.That(mode.Problem, Does.Contain("no such image").And.Contain("Manufacturer"));
    }

    // @BR-admin-load-test-005, @BR-admin-load-test-008
    [Test]
    public async Task Changed_limits_apply_and_are_forgotten_when_the_mode_is_turned_on_again()
    {
        await using var platform = new TestPlatform();
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());
        await SwitchAsync(api, true);

        await SetLimitsAsync(api, Limit("agency", 2, 1024));
        await SetLimitsAsync(api, Limit("identity", 1, 256));

        var mode = await GetModeAsync(api);
        Assert.That(LimitOf(mode, "agency"), Is.EqualTo(new HardwareLimit("agency", 2, 1024)), "kept by the second change");
        Assert.That(LimitOf(mode, "identity").Cpus, Is.EqualTo(1));
        Assert.That(LimitOf(mode, "manufacturer").Cpus, Is.EqualTo(1), "untouched");

        await SwitchAsync(api, false);
        await SwitchAsync(api, true);
        Assert.That(LimitOf(await GetModeAsync(api), "agency"), Is.EqualTo(new HardwareLimit("agency", 1, 512)));
    }

    [Test]
    public async Task Limits_cannot_change_while_the_mode_is_off()
    {
        await using var platform = new TestPlatform();
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());

        var response = await api.PutAsync<object>("api/load-test-mode/limits", Limit("agency", 2, 512));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(platform.Stacks.Changes, Is.Zero);
    }

    // @BR-admin-load-test-006, @BR-admin-load-test-007
    [TestCase("agency", 8, 8_000, true)]
    [TestCase("agency", 16, 512, false, "8")]
    [TestCase("agency", 0, 512, false, "8")]
    [TestCase("agency", 0.001, 512, false, "0.01")]
    [TestCase("agency", 1, 8_001, false, "8000")]
    [TestCase("sql-agency", 2, 2_048, true)]
    [TestCase("sql-agency", 2, 2_047, false, "2048")]
    [TestCase("sqlserver", 2, 2_048, false, "sqlserver")]
    public async Task Limits_outside_the_allowed_range_are_refused(string name, double cpus, int memoryMb, bool accepted, string message = "")
    {
        await using var platform = new TestPlatform();
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());
        await SwitchAsync(api, true);

        var response = await api.PutAsync<object>("api/load-test-mode/limits", Limit(name, cpus, memoryMb));

        Assert.That(response.StatusCode, Is.EqualTo(accepted ? HttpStatusCode.Accepted : HttpStatusCode.BadRequest), response.Message);
        if (!accepted)
        {
            Assert.That(response.Message, Does.Contain(message));
            Assert.That(platform.Stacks.Changes, Is.EqualTo(1), "nothing restarted");
        }
    }

    // @BR-admin-load-test-010
    [Test]
    public async Task Mode_and_limits_cannot_change_while_something_is_in_progress()
    {
        await using var platform = new TestPlatform();
        var api = platform.LoadTests(await platform.LoginAsAdminAsync());

        platform.Stacks.Hold = new TaskCompletionSource();
        await api.PutAsync<object>("api/load-test-mode", new { enabled = true });
        Assert.That((await GetModeAsync(api)).State, Is.EqualTo(ModeState.Changing));
        Assert.That((await api.PutAsync<object>("api/load-test-mode", new { enabled = false })).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        platform.Stacks.Hold.SetResult();
        Assert.That((await WaitForChangeAsync(api)).State, Is.EqualTo(ModeState.On));

        platform.LoadGenerator.State = new GeneratorState(true);
        var store = platform.LoadTestApi.Services.GetService(typeof(LoadTestStore)) as LoadTestStore;
        var test = store!.Add(new LoadTestRecord { Status = LoadTestStatus.Running, DurationMinutes = 1, StartedAt = DateTime.UtcNow });
        Assert.That((await api.PutAsync<object>("api/load-test-mode", new { enabled = false })).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That((await api.PutAsync<object>("api/load-test-mode/limits", Limit("agency", 2, 512))).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        platform.LoadGenerator.End(0);
        store.Update(test with { Status = LoadTestStatus.Completed });
        await SetLimitsAsync(api, Limit("agency", 2, 512));
    }

    // @BR-admin-load-test-005 — the names the compose files use.
    [Test]
    public void Limits_become_the_variables_of_the_compose_files()
    {
        HardwareLimit[] limits = [new("agency", 1.5, 512), new("sql-agency", 2, 2048), new("identity", 1, 256), new("sync", null, null)];

        Assert.That(ComposeStacks.VariablesOf("agency", limits), Is.EquivalentTo(new Dictionary<string, string>
        {
            ["AGENCY_CPUS"] = "1.5",
            ["AGENCY_MEMORY"] = "512M",
            ["SQL_CPUS"] = "2",
            ["SQL_MEMORY"] = "2048M"
        }));
    }

    // @BR-admin-load-test-004
    [Test]
    public void Load_test_mode_turns_the_request_limit_off_in_every_api()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "SupaDupaDotNetBase.slnx")))
        {
            root = root.Parent!;
        }

        foreach (var stack in StackService.Stacks)
        {
            var text = File.ReadAllText(Path.Combine(root.FullName, "docker", stack, "docker-compose.loadtest.yml"));
            var apis = StackService.Apis.Where(s => s.Stack == stack).ToList();
            Assert.That(text, Does.Contain("RateLimiting__Enabled: \"false\""));
            Assert.That(text.Split("<<: *loadtest-env").Length - 1, Is.EqualTo(apis.Count), stack);
            Assert.That(apis.Select(s => $"  {s.Name}:"), Is.All.Matches<string>(text.Contains), stack);
        }
    }

    internal static async Task SwitchAsync(ApiClient api, bool enabled)
    {
        var response = await api.PutAsync<object>("api/load-test-mode", new { enabled });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted), response.Message);
        var mode = await WaitForChangeAsync(api);
        Assert.That(mode.State, Is.EqualTo(enabled ? ModeState.On : ModeState.Off), mode.Problem);
    }

    internal static async Task<LoadTestMode> GetModeAsync(ApiClient api) => (await api.GetAsync<OverviewDto>("api/load-tests")).Data.Mode;

    private static async Task SetLimitsAsync(ApiClient api, object body)
    {
        var response = await api.PutAsync<object>("api/load-test-mode/limits", body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted), response.Message);
        Assert.That((await WaitForChangeAsync(api)).State, Is.EqualTo(ModeState.On));
    }

    private static async Task<LoadTestMode> WaitForChangeAsync(ApiClient api)
    {
        Assert.That(async () => (await GetModeAsync(api)).State, Is.Not.EqualTo(ModeState.Changing).After(10_000, 20));
        return await GetModeAsync(api);
    }

    private static object Limit(string name, double cpus, int memoryMb) => new { limits = new[] { new { name, cpus, memoryMb } } };

    private static HardwareLimit LimitOf(LoadTestMode mode, string name) => mode.Limits.Single(l => l.Name == name);
}
