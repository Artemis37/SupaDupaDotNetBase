---
doc-id: 2026-12-28-admin-load-test
status: ready
---

# Admin Load Tests Implementation Plan

> Frontmatter `status: draft | ready` is the gate (exec-plan requires spec + tech-design + plan to all be `ready`). The user marks Ready after reviewing the plan.

> **For agentic workers:** REQUIRED SUB-SKILL: Use `exec-plan` to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The admin runs load tests, with chosen hardware limits, from the Lab page instead of a terminal.

**Architecture:** A new LoadTest service in its own Docker stack switches the two existing stacks in and out of load-test mode with their own compose files, and runs k6 in a separate container. It keeps the latest 10 results as JSON files. The Lab page polls it every 2 seconds. The tech-design puts all rules in `LoadTestRunner`; here the rules about the mode are in `ModeSwitch`, and both share one lock (`ControlLock`).

**Tech Stack:** .NET 10, ASP.NET Core controllers, NUnit, Docker Compose, k6 2.4.0, Angular 22.

| Task | Result |
|---|---|
| 1 | The k6 script writes its result as JSON, and we know whether 1 CPU is enough for k6 |
| 2 | The LoadTest service can switch the mode and the limits (tested without Docker) |
| 3 | It runs in its own stack and really switches your stacks |
| 4 | It runs, follows and stops load tests |
| 5 | The result says whether a vehicle sync ran |
| 6 | The Lab page has a "Load tests" tab |
| 7 | The old terminal script is gone and the docs are up to date |

**How this code was checked:** on 2026-12-28, tasks 1 to 7 were applied one after another in a scratch copy of the repository. The integration tests passed after tasks 2, 4 and 5 (90 in total), the Angular app built, and the compose file was valid. The code that reads Docker was run against the real containers. **Not checked yet, because it needs downloads or restarts:** everything k6 does, building the LoadTest image, really switching the stacks, and how the page looks. The steps marked **Real check** cover those.

## Global Constraints

From the spec:

- `NFR-admin-load-test-001` (Security) — Whatever restarts the containers performs only these actions: turn load-test mode on, turn it off, and set the listed hardware limits. It accepts them only from the admin, and only from this computer.
- `NFR-admin-load-test-002` (Responsiveness) — Numbers of a running load test are at most 5 seconds old, and stopping it ends new requests within 10 seconds.
- `NFR-admin-load-test-003` (Reliability) — A load generator that stops unexpectedly is noticed within 30 seconds.
- `NFR-admin-load-test-004` (Accuracy) — The accounts a load test uses stay logged in for its whole duration, so no request fails because of an expired login.
- `NFR-admin-load-test-005` (Accuracy) — The load generator uses at most 1 CPU, because it shares the computer with the APIs it measures.
- `NFR-admin-load-test-006` (Independence) — Load tests work when Kibana isn't running.

From the tech-design:

- LoadTest never starts, stops or changes the observability stack.
- `docker/manufacturer` and `docker/agency` compose files are not changed.
- k6 is `grafana/k6:2.4.0`, the Docker CLI comes from `docker:29-cli`.
- No resilience patterns. A new problem goes into `docs/technical/known-problems.md`, without naming the pattern that solves it.

For whoever carries this out:

- **Ask the user before each download**: `grafana/k6:2.4.0` (task 1) and `docker:29-cli` (task 3).
- **Tell the user before the first restart** of their stacks (task 3).
- Work on branch `migrate-to-independant-services` in the main folder: the LoadTest stack uses the `docker/` folder it is started from, with its `.env` files. Don't push.
- Never commit `docker/*/.env`, `src/Frontend/angular.json` or `src/Frontend/package-lock.json`.
- Don't touch containers named `obs-*` or `sqlserver`. They belong to other projects.
- Commands are for Git Bash, from the repository root.
- Changes to existing files are shown as diffs. Line numbers may have moved; the surrounding lines show the place.

---

### Task 1: Load test script

**Files:**
- Create: `tests/LoadTests/load-test.js`

**Interfaces:**
- Consumes: `options`, `setup` and the default function of `tests/LoadTests/stress.js`.
- Produces: one line on stdout when k6 ends: `{"sent":n,"failed":n,"droppedIterations":n,"responseTimes":[{"kind":"…","p95Ms":n|null,"p99Ms":n|null}]}`. Needs the k6 variables `RATE` and `DURATION`.

**Owns:** `@BR-admin-load-test-016`

- [x] **Step 1: Ask the user, then download k6**

```bash
docker pull grafana/k6:2.4.0
```

- [x] **Step 2: See the check fail**

```bash
MSYS_NO_PATHCONV=1 docker run --rm -v "$(pwd -W)/tests/LoadTests:/scripts:ro" grafana/k6:2.4.0 inspect -e RATE=100 -e DURATION=1m /scripts/load-test.js
```

Expected: FAIL, the file `load-test.js` can't be found.

- [x] **Step 3: Write the script**

Create `tests/LoadTests/load-test.js`:

```javascript
// The load test the Lab page starts (service LoadTest): stress.js at a fixed rate, with its result as one line of
// JSON on stdout. Not meant for a terminal: use `k6 run stress.js` there.
//
// @BR-admin-load-test-016 — stress.js calls Identity, Manufacturer and Agency only.

import { options as base } from './stress.js';

export { setup, default } from './stress.js';

const KIND = /^http_req_duration\{endpoint:(.+)\}$/;
const KINDS = Object.keys(base.thresholds).map((name) => KIND.exec(name)).filter(Boolean).map((match) => match[1]);

// Only successful requests: a refused connection fails in about 0 ms and would make a broken API look fast.
const responseTime = (kind) => `http_req_duration{endpoint:${kind},expected_response:true}`;

export const options = {
  ...base,
  thresholds: {
    ...base.thresholds,
    // k6 only keeps numbers per tag for tags named in a threshold. These always pass.
    'http_reqs{scenario:stress}': ['count>=0'],
    ...Object.fromEntries(KINDS.map((kind) => [responseTime(kind), ['p(95)>=0']])),
  },
  summaryTrendStats: [...base.summaryTrendStats, 'count'],
};

export function handleSummary(data) {
  const values = (name) => data.metrics[name]?.values ?? {};

  const result = {
    // {scenario:stress} leaves out the requests that create the accounts.
    sent: values('http_reqs{scenario:stress}').count ?? 0,
    failed: values('http_req_failed{scenario:stress}').passes ?? 0,
    droppedIterations: values('dropped_iterations').count ?? 0,
    responseTimes: KINDS.map((kind) => {
      const times = values(responseTime(kind));
      return times.count > 0 ? { kind, p95Ms: times['p(95)'], p99Ms: times['p(99)'] } : { kind, p95Ms: null, p99Ms: null };
    }),
  };

  return { stdout: `${JSON.stringify(result)}\n` };
}
```

- [x] **Step 4: See the check pass**

Run the command of step 2 again. Expected: JSON with `"executor": "constant-arrival-rate"`, `"duration": "1m0s"`, and thresholds that include `http_reqs{scenario:stress}` and `http_req_duration{endpoint:sell,expected_response:true}`.

- [x] **Step 5: Real check: can k6 send 1,000 requests per second with 1 CPU?**

This sends requests without a login to Identity for 30 seconds. It creates no data and needs no restart. Every answer is an error (401 or 429), which is fine: only k6 is measured.

```bash
MSYS_NO_PATHCONV=1 docker run --rm -i --cpus 1 --memory 1g --network supadupa-manufacturer_default grafana/k6:2.4.0 run --quiet - <<'EOF'
import http from 'k6/http';
export const options = { scenarios: { s: { executor: 'constant-arrival-rate', rate: 1000, timeUnit: '1s', duration: '30s', preAllocatedVUs: 1000, maxVUs: 1000 } } };
export default () => { http.post('http://identity:8080/api/auth/login', '{}', { headers: { 'Content-Type': 'application/json' } }); };
EOF
```

Expected: `http_reqs` close to 1000/s, and no `dropped_iterations` line or a very small number.

**If k6 can't keep up, stop and tell the user the highest rate it reached.** They decide whether to raise the 1 CPU of NFR-admin-load-test-005 or lower the 1,000 of BR-admin-load-test-013. Both are rules in the spec.

- [x] **Step 6: Commit**

```bash
git add tests/LoadTests/load-test.js
git commit -m "Add the k6 script for load tests from the Lab page" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
```

---

### Task 2: Load-test mode and hardware limits

**Files:**
- Create: `src/Services/LoadTest/LoadTest.Api/LoadTest.Api.csproj`
- Create: `src/Services/LoadTest/LoadTest.Api/appsettings.json`
- Create: `src/Services/LoadTest/LoadTest.Api/Program.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/LoadTestOptions.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/StackService.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/Models.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/LoadTestStore.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/ControlLock.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/ApiProbe.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/DockerCli.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/ComposeStacks.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Services/ModeSwitch.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestModeController.cs`
- Create: `src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestsController.cs`
- Modify: `SupaDupaDotNetBase.slnx`
- Test: create `tests/IntegrationTests/LoadTestModeTests.cs`, `tests/IntegrationTests/Infrastructure/LoadTestFakes.cs`; modify `tests/IntegrationTests/Infrastructure/TestPlatform.cs`, `tests/IntegrationTests/IntegrationTests.csproj`

**Interfaces:**
- Consumes: `ApiControllerBase`, `BusinessLogicException` (409), `RequestValidationException` (400) from `src/Shared`.
- Produces:
  - `StackService.All`, `.Apis`, `.UnderTest`, `.Stacks`
  - `IStacks.ReadAsync()`, `IStacks.ApplyAsync(bool loadTestMode, IReadOnlyList<HardwareLimit> limits)`
  - `ModeSwitch.GetAsync()`, `SetEnabledAsync(bool)`, `SetLimitsAsync(IReadOnlyList<HardwareLimit>)`
  - `ApiProbe.FindSilentAsync(IReadOnlyList<StackService>, TimeSpan wait)`
  - `ControlLock.RunAsync<T>(Func<Task<T>>)`
  - `LoadTestStore.All`, `.Active`, `.Add(LoadTestRecord)`, `.Update(LoadTestRecord)`
  - `DockerCli.RunAsync(…)`, `.RunOrThrowAsync(…)`, `DockerException`
  - In the tests: `platform.LoadTests(token)`, `platform.Stacks`, `platform.RestartLoadTestApiAsync()`, `LoadTestModeTests.SwitchAsync(api, enabled)`

**Owns:** `@BR-admin-load-test-001`, `@BR-admin-load-test-002`, `@BR-admin-load-test-003`, `@BR-admin-load-test-004`, `@BR-admin-load-test-005`, `@BR-admin-load-test-006`, `@BR-admin-load-test-007`, `@BR-admin-load-test-008`, `@BR-admin-load-test-009`, `@BR-admin-load-test-010` | `@ADR-admin-load-test-002`, `@ADR-admin-load-test-003`, `@ADR-admin-load-test-006`, `@ADR-admin-load-test-007`

- [x] **Step 1: Write the failing tests**

Create `tests/IntegrationTests/LoadTestModeTests.cs`:

```csharp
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
        Assert.That(platform.Stacks.Changes, Is.Zero);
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

        platform.Stacks.SilentIs();
        await SwitchAsync(api, true);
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
        Assert.That(mode.State, Is.EqualTo(ModeState.Incomplete));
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

        var store = platform.LoadTestApi.Services.GetService(typeof(LoadTestStore)) as LoadTestStore;
        var test = store!.Add(new LoadTestRecord { Status = LoadTestStatus.Running, DurationMinutes = 1, StartedAt = DateTime.UtcNow });
        Assert.That((await api.PutAsync<object>("api/load-test-mode", new { enabled = false })).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That((await api.PutAsync<object>("api/load-test-mode/limits", Limit("agency", 2, 512))).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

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
```

Create `tests/IntegrationTests/Infrastructure/LoadTestFakes.cs`:

```csharp
using System.Collections.Concurrent;
using System.Net;
using LoadTest.Api.Services;

namespace IntegrationTests.Infrastructure;

/// <summary>Both Docker stacks, in memory. The computer has 8 CPUs and 8,000 MB.</summary>
public sealed class FakeStacks : IStacks
{
    private static readonly Dictionary<string, HardwareLimit> LoadTestDefaults = new()
    {
        ["identity"] = new("identity", 0.5, 256),
        ["manufacturer"] = new("manufacturer", 1, 512),
        ["sql-manufacturer"] = new("sql-manufacturer", 2, 2048),
        ["agency"] = new("agency", 1, 512),
        ["sync"] = new("sync", 0.5, 256),
        ["sales"] = new("sales", 0.5, 256),
        ["payment"] = new("payment", 0.5, 256),
        ["sql-agency"] = new("sql-agency", 2, 2048)
    };

    private volatile StacksState _state = Create(loadTestMode: false, []);

    /// <summary>Names of APIs that don't answer.</summary>
    public ConcurrentBag<string> Silent { get; private set; } = [];

    /// <summary>While set, a change waits for it.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public string? FailWith { get; set; }

    public int Changes { get; private set; }

    public void SilentIs(params string[] names) => Silent = [.. names];

    public Task<StacksState> ReadAsync() => Task.FromResult(_state);

    public async Task ApplyAsync(bool loadTestMode, IReadOnlyList<HardwareLimit> limits)
    {
        Changes++;
        if (Hold is { } hold)
        {
            await hold.Task;
        }
        if (FailWith is { } message)
        {
            throw new DockerException(message);
        }
        _state = Create(loadTestMode, limits);
    }

    private static StacksState Create(bool loadTestMode, IReadOnlyList<HardwareLimit> limits) => new(8, 8_000, StackService.All.Select(service =>
    {
        var limit = limits.FirstOrDefault(l => l.Name == service.Name) ?? LoadTestDefaults[service.Name];
        // Outside load-test mode only the database servers have a limit.
        return loadTestMode || service.IsDatabase
            ? new ServiceState(service, true, loadTestMode && !service.IsDatabase, limit.Cpus, limit.MemoryMb)
            : new ServiceState(service, true, false, null, null);
    }).ToList());
}

/// <summary>Answers 401 like a running API, or refuses the connection for the silent ones.</summary>
public sealed class SilentApiHandler(FakeStacks stacks) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        stacks.Silent.Contains(request.RequestUri!.Host.Split('.')[0])
            ? throw new HttpRequestException("Connection refused (simulated)")
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
}
```

Modify `tests/IntegrationTests/Infrastructure/TestPlatform.cs`:

```diff
--- a/tests/IntegrationTests/Infrastructure/TestPlatform.cs
+++ b/tests/IntegrationTests/Infrastructure/TestPlatform.cs
@@ -25,9 +25,11 @@ public sealed class TestPlatform : IAsyncDisposable
 
     private readonly List<SqliteConnection> _keepAliveConnections = new();
+    private readonly Dictionary<string, string> _common;
+    private readonly string _loadTestData = Path.Combine(Path.GetTempPath(), $"load-tests-{Guid.NewGuid():N}");
 
     /// <param name="syncInterval">Pause between scheduled syncs. The default keeps the job quiet during a test.</param>
     public TestPlatform(string syncInterval = "01:00:00")
     {
-        var common = new Dictionary<string, string>
+        var common = _common = new Dictionary<string, string>
         {
             ["Jwt:SecretKey"] = "IntegrationTestsSigningKey-MustBeAtLeast32Characters!",
@@ -103,4 +105,6 @@ public sealed class TestPlatform : IAsyncDisposable
                     new OutageSimulatingHandler(ManufacturerOutage, ManufacturerApi.Server.CreateHandler()));
         });
+
+        LoadTestApi = CreateLoadTestApi();
     }
 
@@ -111,5 +115,7 @@ public sealed class TestPlatform : IAsyncDisposable
     public ServiceFactory<Payment.Api.Controllers.PaymentsController> PaymentApi { get; }
     public ServiceFactory<Sales.Api.Controllers.OrdersController> SalesApi { get; }
+    public ServiceFactory<LoadTest.Api.Controllers.LoadTestsController> LoadTestApi { get; private set; }
     public ManufacturerOutage ManufacturerOutage { get; } = new();
+    public FakeStacks Stacks { get; } = new();
 
     public ApiClient Identity(string? token = null) => new(IdentityApi.CreateClient(), token);
@@ -123,4 +129,35 @@ public sealed class TestPlatform : IAsyncDisposable
     public ApiClient Sales(string? token = null) => new(SalesApi.CreateClient(), token);
 
+    public ApiClient LoadTests(string? token = null) => new(LoadTestApi.CreateClient(), token);
+
+    /// <summary>Stops the LoadTest service and starts it again on the same data.</summary>
+    public async Task RestartLoadTestApiAsync()
+    {
+        await LoadTestApi.DisposeAsync();
+        LoadTestApi = CreateLoadTestApi();
+    }
+
+    private ServiceFactory<LoadTest.Api.Controllers.LoadTestsController> CreateLoadTestApi()
+    {
+        var settings = new Dictionary<string, string>
+        {
+            ["LoadTest:DataPath"] = _loadTestData,
+            ["LoadTest:MonitorInterval"] = "00:00:00.050",
+            ["LoadTest:AnswerWait"] = "00:00:00",
+            ["LoadTest:StopWait"] = "00:00:00.200"
+        };
+        foreach (var api in LoadTest.Api.Services.StackService.Apis)
+        {
+            settings[$"Services:{api.DisplayName}:BaseUrl"] = $"http://{api.Name}.test";
+        }
+
+        return new(With(_common, settings), _ => Task.CompletedTask, services =>
+        {
+            services.AddSingleton<LoadTest.Api.Services.IStacks>(Stacks);
+            services.AddHttpClient(LoadTest.Api.Services.ApiProbe.HttpClientName)
+                .ConfigurePrimaryHttpMessageHandler(() => new SilentApiHandler(Stacks));
+        });
+    }
+
     public static string UniqueName(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(prefix.Length + 17, 50)];
 
@@ -214,4 +251,5 @@ public sealed class TestPlatform : IAsyncDisposable
     public async ValueTask DisposeAsync()
     {
+        await LoadTestApi.DisposeAsync();
         await SalesApi.DisposeAsync();
         await PaymentApi.DisposeAsync();
@@ -225,4 +263,9 @@ public sealed class TestPlatform : IAsyncDisposable
             await connection.DisposeAsync();
         }
+
+        if (Directory.Exists(_loadTestData))
+        {
+            Directory.Delete(_loadTestData, recursive: true);
+        }
     }
 
```

Modify `tests/IntegrationTests/IntegrationTests.csproj`:

```diff
--- a/tests/IntegrationTests/IntegrationTests.csproj
+++ b/tests/IntegrationTests/IntegrationTests.csproj
@@ -22,4 +22,5 @@
     <ProjectReference Include="..\..\src\Services\Payment\Payment.Api\Payment.Api.csproj" />
     <ProjectReference Include="..\..\src\Services\Sales\Sales.Api\Sales.Api.csproj" />
+    <ProjectReference Include="..\..\src\Services\LoadTest\LoadTest.Api\LoadTest.Api.csproj" />
   </ItemGroup>
 
```

- [x] **Step 2: Run them and see them fail**

```bash
dotnet test tests/IntegrationTests --filter "FullyQualifiedName~LoadTest"
```

Expected: FAIL to build, `LoadTest.Api` doesn't exist.

- [x] **Step 3: Create the project and its data types**

Create `src/Services/LoadTest/LoadTest.Api/LoadTest.Api.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <DockerDefaultTargetOS>Linux</DockerDefaultTargetOS>
    <DockerfileContext>..\..\..\..</DockerfileContext>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.VisualStudio.Azure.Containers.Tools.Targets" Version="1.23.0" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\..\Shared\Shared.Web\Shared.Web.csproj" />
  </ItemGroup>

</Project>
```

Create `src/Services/LoadTest/LoadTest.Api/appsettings.json`:

```json
{
  "Serilog": {
    "MinimumLevel": {
      "Default": "Information",
      "Override": {
        "Microsoft.AspNetCore": "Warning",
        "System.Net.Http.HttpClient": "Warning"
      }
    }
  },
  "LoadTest": {
    "DataPath": "/data",
    "StacksPath": "/stacks",
    "ScriptsPath": "/app/scripts",
    "MonitorInterval": "00:00:02",
    "AnswerWait": "00:01:00",
    "StopWait": "00:00:05"
  },
  "AllowedHosts": "*"
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/LoadTestOptions.cs`:

```csharp
namespace LoadTest.Api.Services;

public class LoadTestOptions
{
    public const string SectionName = "LoadTest";

    /// <summary>Folder with one JSON file per load test.</summary>
    public string DataPath { get; set; } = "/data";

    /// <summary>The repository's docker folder, which holds both stacks.</summary>
    public string StacksPath { get; set; } = "/stacks";

    /// <summary>Folder with load-test.js and stress.js.</summary>
    public string ScriptsPath { get; set; } = "/app/scripts";

    /// <summary>How often a running load test is checked.</summary>
    public TimeSpan MonitorInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How long the APIs get to answer after a restart.</summary>
    public TimeSpan AnswerWait { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How long the load generator gets to stop before it is stopped by force.</summary>
    public TimeSpan StopWait { get; set; } = TimeSpan.FromSeconds(5);
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/StackService.cs`:

```csharp
namespace LoadTest.Api.Services;

/// <summary>An API or database server that load-test mode changes. This list is the only thing LoadTest can touch.</summary>
public sealed record StackService(string Name, string DisplayName, string Stack, string Variable, bool IsDatabase = false)
{
    public string ContainerName => $"supadupa-{Stack}-{Name}-1";

    /// <summary>Where the service listens, for the load generator (a container in the same Docker network).</summary>
    public string InternalUrl => $"http://{Name}:8080";

    public static readonly IReadOnlyList<string> Stacks = ["manufacturer", "agency"];

    public static readonly IReadOnlyList<StackService> All =
    [
        new("identity", "Identity", "manufacturer", "IDENTITY"),
        new("manufacturer", "Manufacturer", "manufacturer", "MANUFACTURER"),
        new("sql-manufacturer", "Manufacturer database", "manufacturer", "SQL", IsDatabase: true),
        new("agency", "Agency", "agency", "AGENCY"),
        new("sync", "Sync", "agency", "SYNC"),
        new("sales", "Sales", "agency", "SALES"),
        new("payment", "Payment", "agency", "PAYMENT"),
        new("sql-agency", "Agency database", "agency", "SQL", IsDatabase: true)
    ];

    public static readonly IReadOnlyList<StackService> Apis = All.Where(s => !s.IsDatabase).ToList();

    /// <summary>The APIs a load test sends requests to.</summary>
    public static readonly IReadOnlyList<StackService> UnderTest = All.Where(s => s.Name is "identity" or "manufacturer" or "agency").ToList();
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/Models.cs`:

```csharp
namespace LoadTest.Api.Services;

public enum ModeState { Off, Changing, On, Incomplete }

public enum LoadTestStatus { Preparing, Running, Completed, Stopped, Failed }

public enum SyncRan { Unknown, No, Yes }

/// <summary>The most CPU and memory one service may use. Null means no limit.</summary>
public sealed record HardwareLimit(string Name, double? Cpus, int? MemoryMb);

public sealed record LoadTestMode(ModeState State, string? Problem, double MaxCpus, int MaxMemoryMb, IReadOnlyList<HardwareLimit> Limits);

/// <summary>Null when no request of this kind succeeded.</summary>
public sealed record ResponseTime(string Kind, double? P95Ms, double? P99Ms);

/// <summary>One load test, running or finished.</summary>
public sealed record LoadTestRecord
{
    public int Id { get; init; }
    public LoadTestStatus Status { get; init; }
    /// <summary>Why it failed.</summary>
    public string? Reason { get; init; }
    public DateTime? StopRequestedAt { get; init; }
    public bool StopRequested => StopRequestedAt != null;

    public int TargetRate { get; init; }
    public int DurationMinutes { get; init; }
    public IReadOnlyList<HardwareLimit> Limits { get; init; } = [];

    public DateTime StartedAt { get; init; }
    /// <summary>When the first request was seen, after the test accounts were created.</summary>
    public DateTime? RunningSince { get; init; }
    public DateTime? EndedAt { get; init; }
    public double ElapsedSeconds { get; init; }

    public long Sent { get; init; }
    public long Failed { get; init; }
    public long Dropped { get; init; }
    /// <summary>Requests per second: over the last 5 seconds while running, over the whole test afterwards.</summary>
    public double ReachedRate { get; init; }
    public IReadOnlyList<ResponseTime> ResponseTimes { get; init; } = [];
    public SyncRan SyncRan { get; init; }

    public bool IsActive => Status is LoadTestStatus.Preparing or LoadTestStatus.Running;
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/LoadTestStore.cs`:

```csharp
using System.Text.Json;
using Microsoft.Extensions.Options;
using Shared.Web.Extensions;

namespace LoadTest.Api.Services;

/// <summary>Keeps the latest load tests, one JSON file each.</summary>
// @ADR-admin-load-test-007 — files, because both database servers are part of what is being tested.
public sealed class LoadTestStore
{
    private const int Kept = 10;

    private readonly Lock _lock = new();
    private readonly string _folder;
    private readonly SortedDictionary<int, LoadTestRecord> _tests = new();

    public LoadTestStore(IOptions<LoadTestOptions> options)
    {
        _folder = options.Value.DataPath;
        Directory.CreateDirectory(_folder);
        foreach (var file in Directory.GetFiles(_folder, "*.json"))
        {
            var test = JsonSerializer.Deserialize<LoadTestRecord>(File.ReadAllText(file), ServiceDefaultsExtensions.JsonOptions)!;
            _tests[test.Id] = test;
        }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<LoadTestRecord> All
    {
        get { lock (_lock) { return _tests.Values.Reverse().ToList(); } }
    }

    public LoadTestRecord? Active => All.FirstOrDefault(t => t.IsActive);

    public LoadTestRecord Add(LoadTestRecord test)
    {
        lock (_lock)
        {
            test = test with { Id = _tests.Count == 0 ? 1 : _tests.Keys.Max() + 1 };
            Write(test);
            return test;
        }
    }

    public void Update(LoadTestRecord test)
    {
        lock (_lock)
        {
            Write(test);

            // @BR-admin-load-test-027 — an 11th finished test pushes out the oldest.
            var finished = _tests.Values.Where(t => !t.IsActive).ToList();
            foreach (var old in finished.Take(finished.Count - Kept))
            {
                _tests.Remove(old.Id);
                File.Delete(PathOf(old.Id));
            }
        }
    }

    private void Write(LoadTestRecord test)
    {
        // Written next to the target first, so a crash halfway never leaves half a file.
        var temporary = PathOf(test.Id) + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(test, ServiceDefaultsExtensions.JsonOptions));
        File.Move(temporary, PathOf(test.Id), overwrite: true);
        _tests[test.Id] = test;
    }

    private string PathOf(int id) => Path.Combine(_folder, $"{id}.json");
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/ControlLock.cs`:

```csharp
namespace LoadTest.Api.Services;

/// <summary>Held while deciding whether a load test or a mode change may start, so two requests can't both be let through.</summary>
public sealed class ControlLock
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        await _semaphore.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
```

Modify `SupaDupaDotNetBase.slnx`:

```diff
--- a/SupaDupaDotNetBase.slnx
+++ b/SupaDupaDotNetBase.slnx
@@ -28,4 +28,7 @@
     <Project Path="src/Services/Identity/Identity.Infrastructure/Identity.Infrastructure.csproj" />
   </Folder>
+  <Folder Name="/src/Services/LoadTest/">
+    <Project Path="src/Services/LoadTest/LoadTest.Api/LoadTest.Api.csproj" />
+  </Folder>
   <Folder Name="/src/Services/Manufacturer/">
     <Project Path="src/Services/Manufacturer/Manufacturer.Api/Manufacturer.Api.csproj" />
```

- [x] **Step 4: Read and switch the stacks through Docker**

Create `src/Services/LoadTest/LoadTest.Api/Services/ApiProbe.cs`:

```csharp
namespace LoadTest.Api.Services;

/// <summary>Asks whether an API answers. Any HTTP answer counts, a 401 too: it proves the API is up.</summary>
public sealed class ApiProbe
{
    public const string HttpClientName = "probe";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public ApiProbe(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    /// <summary>The services that don't answer, asked again every second until <paramref name="wait"/> is over.</summary>
    public async Task<IReadOnlyList<StackService>> FindSilentAsync(IReadOnlyList<StackService> services, TimeSpan wait)
    {
        var deadline = DateTime.UtcNow + wait;
        while (true)
        {
            var answers = await Task.WhenAll(services.Select(AnswersAsync));
            services = services.Where((_, i) => !answers[i]).ToList();
            if (services.Count == 0 || DateTime.UtcNow >= deadline)
            {
                return services;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    private async Task<bool> AnswersAsync(StackService service)
    {
        var url = _configuration[$"Services:{service.DisplayName}:BaseUrl"]
            ?? throw new InvalidOperationException($"Services:{service.DisplayName}:BaseUrl is not configured.");
        try
        {
            using var response = await _httpClientFactory.CreateClient(HttpClientName).GetAsync(url);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/DockerCli.cs`:

```csharp
using System.Diagnostics;

namespace LoadTest.Api.Services;

public sealed class DockerException(string message) : Exception(message);

public sealed record DockerResult(int ExitCode, string Output, string Errors)
{
    public string LastErrorLine => Errors.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "no message";
}

/// <summary>Runs the docker command. The only code that touches Docker.</summary>
// @ADR-admin-load-test-002 — the CLI over the mounted socket, because Compose is only available as a CLI.
public sealed class DockerCli
{
    public async Task<DockerResult> RunAsync(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? variables = null)
    {
        // A list of arguments, never a shell string, so no value can turn into another command.
        var start = new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true };

        // @ADR-admin-load-test-003 — Compose lets the caller's variables win over .env, so LoadTest's own settings
        // (ASPNETCORE_ENVIRONMENT and so on) must not reach it.
        start.Environment.Clear();
        foreach (var name in new[] { "PATH", "HOME" })
        {
            start.Environment[name] = Environment.GetEnvironmentVariable(name);
        }
        foreach (var (name, value) in variables ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return new DockerResult(process.ExitCode, await output, await errors);
    }

    /// <summary>Like <see cref="RunAsync"/>, but a failed command throws with Docker's own message.</summary>
    public async Task<string> RunOrThrowAsync(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? variables = null)
    {
        var result = await RunAsync(arguments, variables);
        return result.ExitCode == 0 ? result.Output : throw new DockerException($"Docker: {result.LastErrorLine}");
    }
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/ComposeStacks.cs`:

```csharp
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace LoadTest.Api.Services;

/// <summary>What Docker says about one service right now.</summary>
public sealed record ServiceState(StackService Service, bool Running, bool InLoadTestMode, double? Cpus, int? MemoryMb);

public sealed record StacksState(double MaxCpus, int MaxMemoryMb, IReadOnlyList<ServiceState> Services);

public interface IStacks
{
    Task<StacksState> ReadAsync();

    /// <summary>Restarts both stacks where needed. Limits that aren't given get their default. Throws <see cref="DockerException"/>.</summary>
    Task ApplyAsync(bool loadTestMode, IReadOnlyList<HardwareLimit> limits);
}

/// <summary>Reads and switches the two stacks with the same compose files a person would use.</summary>
public sealed class ComposeStacks : IStacks
{
    private readonly DockerCli _docker;
    private readonly string _folder;
    private (double Cpus, int MemoryMb)? _maximum;

    public ComposeStacks(DockerCli docker, IOptions<LoadTestOptions> options)
    {
        _docker = docker;
        _folder = options.Value.StacksPath;
    }

    public async Task<StacksState> ReadAsync()
    {
        var maximum = _maximum ??= await ReadMaximumAsync();

        // Exits with 1 when a container doesn't exist, but still prints the ones that do.
        var inspect = await _docker.RunAsync(["inspect", .. StackService.All.Select(s => s.ContainerName)]);
        using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(inspect.Output) ? "[]" : inspect.Output);
        var containers = json.RootElement.EnumerateArray().ToDictionary(c => c.GetProperty("Name").GetString()!.TrimStart('/'));

        var services = StackService.All
            .Select(s => containers.TryGetValue(s.ContainerName, out var container)
                ? Read(s, container)
                : new ServiceState(s, false, false, null, null))
            .ToList();
        return new StacksState(maximum.Cpus, maximum.MemoryMb, services);
    }

    public async Task ApplyAsync(bool loadTestMode, IReadOnlyList<HardwareLimit> limits)
    {
        foreach (var stack in StackService.Stacks)
        {
            List<string> arguments = ["compose", "-f", $"{_folder}/{stack}/docker-compose.yml"];
            if (loadTestMode)
            {
                // @BR-admin-load-test-004 — this file turns the request limit off.
                arguments.AddRange(["-f", $"{_folder}/{stack}/docker-compose.loadtest.yml"]);
            }
            arguments.AddRange(["up", "-d", "--no-build", "--wait", "--wait-timeout", "180"]);

            await _docker.RunOrThrowAsync(arguments, VariablesOf(stack, limits));
        }
    }

    /// <summary>The variables the compose files read their limits from, such as AGENCY_CPUS and AGENCY_MEMORY.</summary>
    public static Dictionary<string, string> VariablesOf(string stack, IReadOnlyList<HardwareLimit> limits)
    {
        var variables = new Dictionary<string, string>();
        foreach (var service in StackService.All.Where(s => s.Stack == stack))
        {
            var limit = limits.FirstOrDefault(l => l.Name == service.Name);
            if (limit?.Cpus is { } cpus)
            {
                variables[$"{service.Variable}_CPUS"] = cpus.ToString(CultureInfo.InvariantCulture);
            }
            if (limit?.MemoryMb is { } memory)
            {
                variables[$"{service.Variable}_MEMORY"] = $"{memory}M";
            }
        }
        return variables;
    }

    private static ServiceState Read(StackService service, JsonElement container)
    {
        var host = container.GetProperty("HostConfig");
        var cpus = host.GetProperty("NanoCpus").GetInt64();
        var memory = host.GetProperty("Memory").GetInt64();
        // Only this one variable is read. The others hold passwords and must not leave this method.
        var inLoadTestMode = container.GetProperty("Config").GetProperty("Env").EnumerateArray()
            .Any(e => string.Equals(e.GetString(), "RateLimiting__Enabled=false", StringComparison.OrdinalIgnoreCase));

        return new ServiceState(
            service,
            container.GetProperty("State").GetProperty("Status").GetString() == "running",
            inLoadTestMode,
            cpus == 0 ? null : cpus / 1e9,
            memory == 0 ? null : (int)(memory / 1024 / 1024));
    }

    private async Task<(double, int)> ReadMaximumAsync()
    {
        using var info = JsonDocument.Parse(await _docker.RunOrThrowAsync(["info", "--format", "{{json .}}"]));
        return (info.RootElement.GetProperty("NCPU").GetDouble(), (int)(info.RootElement.GetProperty("MemTotal").GetInt64() / 1024 / 1024));
    }
}
```

- [x] **Step 5: Add the rules and the endpoints**

Create `src/Services/LoadTest/LoadTest.Api/Services/ModeSwitch.cs`:

```csharp
using Microsoft.Extensions.Options;
using Shared.Application.Exceptions;

namespace LoadTest.Api.Services;

/// <summary>Turns load-test mode on and off and changes hardware limits.</summary>
public sealed class ModeSwitch
{
    private const int MinDatabaseMemoryMb = 2048;
    // Docker refuses less.
    private const int MinMemoryMb = 6;

    private readonly IStacks _stacks;
    private readonly ApiProbe _probe;
    private readonly LoadTestStore _store;
    private readonly ControlLock _lock;
    private readonly LoadTestOptions _options;
    private readonly ILogger<ModeSwitch> _logger;

    private volatile bool _changing;
    private volatile string? _problem;

    public ModeSwitch(IStacks stacks, ApiProbe probe, LoadTestStore store, ControlLock controlLock, IOptions<LoadTestOptions> options, ILogger<ModeSwitch> logger)
    {
        _stacks = stacks;
        _probe = probe;
        _store = store;
        _lock = controlLock;
        _options = options.Value;
        _logger = logger;
    }

    // @BR-admin-load-test-003, @ADR-admin-load-test-006 — read from the containers each time, so it stays on until
    // someone turns it off, and is right after a restart or a manual `docker compose`.
    public async Task<LoadTestMode> GetAsync()
    {
        var stacks = await _stacks.ReadAsync();
        var (state, problem) = Judge(stacks);
        return new LoadTestMode(state, problem, stacks.MaxCpus, stacks.MaxMemoryMb,
            stacks.Services.Select(s => new HardwareLimit(s.Service.Name, s.Cpus, s.MemoryMb)).ToList());
    }

    /// <summary>Starts the change and returns. <see cref="GetAsync"/> tells when it is done.</summary>
    // @BR-admin-load-test-002
    // @BR-admin-load-test-008, @BR-admin-load-test-009 — no limits are passed on, so every service gets its default.
    public Task SetEnabledAsync(bool enabled) => _lock.RunAsync(() =>
    {
        ThrowIfBusy();
        StartChange(enabled, []);
        return Task.FromResult(true);
    });

    // @BR-admin-load-test-005
    public Task SetLimitsAsync(IReadOnlyList<HardwareLimit> changes) => _lock.RunAsync(async () =>
    {
        ThrowIfBusy();
        var mode = await GetAsync();
        if (mode.State == ModeState.Off)
        {
            throw new BusinessLogicException("Turn load-test mode on first. Limits can only change while it is on.");
        }

        foreach (var change in changes)
        {
            Validate(change, mode);
        }

        // Limits that weren't sent keep their current value.
        StartChange(true, mode.Limits.Select(current => changes.FirstOrDefault(c => c.Name == current.Name) ?? current).ToList());
        return true;
    });

    private (ModeState, string?) Judge(StacksState stacks)
    {
        if (_changing)
        {
            return (ModeState.Changing, null);
        }
        if (_problem is { } problem)
        {
            return (ModeState.Incomplete, problem);
        }

        var apis = stacks.Services.Where(s => !s.Service.IsDatabase).ToList();
        if (apis.All(s => !s.InLoadTestMode))
        {
            return (ModeState.Off, null);
        }

        // @BR-admin-load-test-002 — one API that isn't running or was left behind means the mode doesn't count as on.
        var missing = apis.Where(s => !s.Running || !s.InLoadTestMode).Select(s => s.Service.DisplayName).ToList();
        return missing.Count == 0
            ? (ModeState.On, null)
            : (ModeState.Incomplete, $"Not running in load-test mode: {string.Join(", ", missing)}.");
    }

    // @BR-admin-load-test-010
    private void ThrowIfBusy()
    {
        if (_store.Active != null)
        {
            throw new BusinessLogicException("A load test is running. Stop it or wait until it ends.");
        }
        if (_changing)
        {
            throw new BusinessLogicException("Load-test mode is already changing. Wait until it is done.");
        }
    }

    private static void Validate(HardwareLimit limit, LoadTestMode mode)
    {
        var service = StackService.All.FirstOrDefault(s => s.Name == limit.Name)
            ?? throw new RequestValidationException($"Unknown service '{limit.Name}'.");

        // @BR-admin-load-test-006
        if (limit.Cpus is not > 0 || limit.Cpus > mode.MaxCpus)
        {
            throw new RequestValidationException(FormattableString.Invariant(
                $"{service.DisplayName}: CPUs must be more than 0 and at most {mode.MaxCpus}."));
        }

        // @BR-admin-load-test-007
        var minimum = service.IsDatabase ? MinDatabaseMemoryMb : MinMemoryMb;
        if (limit.MemoryMb is not { } memory || memory < minimum || memory > mode.MaxMemoryMb)
        {
            throw new RequestValidationException($"{service.DisplayName}: memory must be from {minimum} to {mode.MaxMemoryMb} MB.");
        }
    }

    private static string DescribeSilent(IReadOnlyList<StackService> silent) =>
        $"No answer after the restart from {string.Join(", ", silent.Select(s => s.DisplayName))}.";

    private void StartChange(bool enabled, IReadOnlyList<HardwareLimit> limits)
    {
        _changing = true;
        _problem = null;
        // Takes up to a few minutes, so nobody waits for it.
        _ = Task.Run(async () =>
        {
            try
            {
                _logger.LogInformation("Changing the stacks: load-test mode {Enabled}, limits {Limits}", enabled, limits);
                await _stacks.ApplyAsync(enabled, limits);
                var silent = await _probe.FindSilentAsync(StackService.Apis, _options.AnswerWait);
                _problem = silent.Count == 0 ? null : DescribeSilent(silent);
            }
            catch (DockerException ex)
            {
                // Docker's message often doesn't say which service is down.
                _logger.LogError(ex, "Changing the stacks failed");
                var silent = await _probe.FindSilentAsync(StackService.Apis, TimeSpan.Zero);
                _problem = silent.Count == 0 ? ex.Message : $"{DescribeSilent(silent)} {ex.Message}";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Changing the stacks failed");
                _problem = "The change failed. See the log of the LoadTest service.";
            }
            finally
            {
                _changing = false;
            }
        });
    }
}
```

Create `src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestModeController.cs`:

```csharp
using System.ComponentModel.DataAnnotations;
using LoadTest.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace LoadTest.Api.Controllers;

public class SetModeRequest
{
    [Required]
    public bool? Enabled { get; set; }
}

public class SetLimitsRequest
{
    /// <summary>Only the limits to change. The others keep their current value.</summary>
    [Required, MinLength(1)]
    public List<HardwareLimit> Limits { get; set; } = [];
}

// @BR-admin-load-test-001
[Route("api/load-test-mode")]
[Authorize(Roles = Roles.Admin)]
public class LoadTestModeController : ApiControllerBase
{
    private readonly ModeSwitch _mode;

    public LoadTestModeController(ModeSwitch mode)
    {
        _mode = mode;
    }

    /// <summary>Restarts both stacks in or out of load-test mode. GET api/load-tests shows when it is done.</summary>
    [HttpPut]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Set([FromBody] SetModeRequest request)
    {
        await _mode.SetEnabledAsync(request.Enabled!.Value);
        return Accepted(ApiResponse<object>.SuccessResponse(true, "Load-test mode is changing"));
    }

    [HttpPut("limits")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> SetLimits([FromBody] SetLimitsRequest request)
    {
        await _mode.SetLimitsAsync(request.Limits);
        return Accepted(ApiResponse<object>.SuccessResponse(true, "Hardware limits are changing"));
    }
}
```

Create `src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestsController.cs`:

```csharp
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
```

Create `src/Services/LoadTest/LoadTest.Api/Program.cs`:

```csharp
using LoadTest.Api.Services;
using Shared.Web.Extensions;

const string ServiceTitle = "Load test API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddOptions<LoadTestOptions>().BindConfiguration(LoadTestOptions.SectionName);
builder.Services.AddSingleton<ControlLock>();
builder.Services.AddSingleton<LoadTestStore>();
builder.Services.AddSingleton<DockerCli>();
builder.Services.AddSingleton<IStacks, ComposeStacks>();
builder.Services.AddSingleton<ModeSwitch>();
builder.Services.AddSingleton<ApiProbe>();
builder.Services.AddHttpClient(ApiProbe.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(3));

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
```

- [x] **Step 6: Run the tests and see them pass**

```bash
dotnet test tests/IntegrationTests --filter "FullyQualifiedName~LoadTest"
```

Expected: PASS, 16 tests.

- [x] **Step 7: Commit**

```bash
git add src/Services/LoadTest tests/IntegrationTests SupaDupaDotNetBase.slnx
git commit -m "Add the LoadTest service with load-test mode and hardware limits" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
```

---

### Task 3: The LoadTest stack

**Files:**
- Create: `src/Services/LoadTest/LoadTest.Api/Dockerfile`, `docker/loadtest/docker-compose.yml`, `docker/loadtest/docker-compose.dcproj`
- Modify: `SupaDupaDotNetBase.slnx`

**Interfaces:**
- Consumes: the service of task 2, `load-test.js` of task 1.
- Produces: LoadTest on `http://127.0.0.1:5107`, the Docker network `supadupa-loadtest_default`, and `/app/scripts` with both k6 scripts in the container.

**Owns:** `@ADR-admin-load-test-001`

- [x] **Step 1: See the check fail**

```bash
docker compose -f docker/loadtest/docker-compose.yml config -q
```

Expected: FAIL, no such file.

- [x] **Step 2: Write the image and the stack**

Create `src/Services/LoadTest/LoadTest.Api/Dockerfile`:

```dockerfile
# syntax=docker/dockerfile:1
# LoadTest service image. Build from the repository root:
#   docker build -f src/Services/LoadTest/LoadTest.Api/Dockerfile -t supadupa/loadtest-api .
# or run its whole stack with: docker compose -f docker/loadtest/docker-compose.yml up --build

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
# Runs as root, because the Docker socket only accepts root.
WORKDIR /app
# The docker command and its compose plugin.
COPY --from=docker:29-cli /usr/local/bin/docker /usr/local/bin/docker
COPY --from=docker:29-cli /usr/local/libexec/docker/cli-plugins/docker-compose /usr/local/libexec/docker/cli-plugins/docker-compose
# Copied into the load generator each time a load test starts.
COPY tests/LoadTests/load-test.js tests/LoadTests/stress.js scripts/
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Restore using only the project files, so this layer stays cached until a dependency changes.
COPY ["Directory.Build.props", "./"]
COPY ["src/Shared/Shared.Application/Shared.Application.csproj", "src/Shared/Shared.Application/"]
COPY ["src/Shared/Shared.Web/Shared.Web.csproj", "src/Shared/Shared.Web/"]
COPY ["src/Services/LoadTest/LoadTest.Api/LoadTest.Api.csproj", "src/Services/LoadTest/LoadTest.Api/"]
RUN dotnet restore "src/Services/LoadTest/LoadTest.Api/LoadTest.Api.csproj"

COPY . .
WORKDIR "/src/src/Services/LoadTest/LoadTest.Api"
RUN dotnet build "./LoadTest.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build --no-restore

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./LoadTest.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false --no-restore

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "LoadTest.Api.dll"]
```

Create `docker/loadtest/docker-compose.yml`:

```yaml
# @ADR-admin-load-test-001 — its own stack, because turning load-test mode on restarts the other two.
#
# Load test stack: the LoadTest service behind the Lab page's "Load tests" tab. Start it once; it comes back with Docker.
#
#   docker pull grafana/k6:2.4.0
#   docker compose -f docker/loadtest/docker-compose.yml up --build -d
#
#   LoadTest  http://127.0.0.1:5107/swagger   reachable from this computer only
#
# LoadTest restarts the other two stacks with their own compose files. It never touches the monitoring stack.
# It can't see variables that you set in a terminal ($env:NAME). A value that isn't the default, such as DB_PASSWORD,
# must be in the .env file of that stack (docker/manufacturer/.env, docker/agency/.env).
#
# Override with a .env file next to this file: JWT_SECRET_KEY (the same one as in the other stacks), OTLP_ENDPOINT.

name: supadupa-loadtest

services:
  loadtest:
    image: supadupa/loadtest-api
    build:
      context: ../..
      dockerfile: src/Services/LoadTest/LoadTest.Api/Dockerfile
    restart: unless-stopped
    extra_hosts:
      - "host.docker.internal:host-gateway"
    environment:
      ASPNETCORE_ENVIRONMENT: ${ASPNETCORE_ENVIRONMENT:-Development}
      ASPNETCORE_HTTP_PORTS: "8080"
      Jwt__SecretKey: ${JWT_SECRET_KEY:-YourSuperSecretKeyForJWTTokenSigningMustBeAtLeast32Characters!}
      Jwt__Issuer: SupaDupaBase
      Jwt__Audience: SupaDupaBaseAPI
      Jwt__ExpirationMinutes: "60"
      Observability__OtlpEndpoint: ${OTLP_ENDPOINT-http://host.docker.internal:4317}
      Services__Identity__BaseUrl: http://host.docker.internal:5101
      Services__Manufacturer__BaseUrl: http://host.docker.internal:5102
      Services__Agency__BaseUrl: http://host.docker.internal:5103
      Services__Sync__BaseUrl: http://host.docker.internal:5104
      Services__Sales__BaseUrl: http://host.docker.internal:5105
      Services__Payment__BaseUrl: http://host.docker.internal:5106
    ports:
      - "127.0.0.1:5107:8080"
    volumes:
      # Full control over Docker. See known problem 20.
      - /var/run/docker.sock:/var/run/docker.sock
      - ..:/stacks:ro
      - load-tests:/data

volumes:
  load-tests:
```

Create `docker/loadtest/docker-compose.dcproj`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<!-- Visual Studio Docker Compose project: set it as the startup project and press F5 to run the load test stack
     (docker-compose.yml in this folder) with the debugger attached. -->
<Project ToolsVersion="15.0" Sdk="Microsoft.Docker.Sdk">
  <PropertyGroup Label="Globals">
    <ProjectVersion>2.1</ProjectVersion>
    <DockerTargetOS>Linux</DockerTargetOS>
    <!-- Same stack name as the "name:" in docker-compose.yml, so VS and `docker compose` share containers and the database volume. -->
    <DockerComposeProjectName>supadupa-loadtest</DockerComposeProjectName>
    <DockerPublishLocally>False</DockerPublishLocally>
    <ProjectGuid>{5C0E7B32-94AD-4F1B-A6D8-2B7E1C93F4A6}</ProjectGuid>
    <DockerLaunchAction>LaunchBrowser</DockerLaunchAction>
    <DockerServiceName>loadtest</DockerServiceName>
    <DockerServiceUrl>http://localhost:5107/swagger</DockerServiceUrl>
  </PropertyGroup>
  <ItemGroup>
    <None Include="docker-compose.yml" />
  </ItemGroup>
</Project>
```

Modify `SupaDupaDotNetBase.slnx`:

```diff
--- a/SupaDupaDotNetBase.slnx
+++ b/SupaDupaDotNetBase.slnx
@@ -6,4 +6,9 @@
     </Project>
   </Folder>
+  <Folder Name="/docker/loadtest/">
+    <Project Path="docker/loadtest/docker-compose.dcproj">
+      <Build />
+    </Project>
+  </Folder>
   <Folder Name="/docker/manufacturer/">
     <Project Path="docker/manufacturer/docker-compose.dcproj">
```

- [x] **Step 3: Ask the user, then build and start it**

The build downloads `docker:29-cli`.

```bash
docker compose -f docker/loadtest/docker-compose.yml config -q
docker compose -f docker/loadtest/docker-compose.yml up --build -d
docker exec supadupa-loadtest-loadtest-1 docker compose version
MSYS_NO_PATHCONV=1 docker exec supadupa-loadtest-loadtest-1 ls /stacks /app/scripts
```

Expected: a Compose version, then `agency loadtest manufacturer` and `load-test.js stress.js`.

- [x] **Step 4: Real check: it only answers this computer, and only the admin**

```bash
# ADMIN_USERNAME and ADMIN_PASSWORD: the admin login of the Lab page. Its defaults are in docker/manufacturer/docker-compose.yml.
TOKEN=$(curl -s localhost:5101/api/auth/login -H 'Content-Type: application/json' \
  -d "{\"username\":\"$ADMIN_USERNAME\",\"password\":\"$ADMIN_PASSWORD\"}" | python -c "import json,sys; print(json.load(sys.stdin)['data']['token'])")
api() { curl -s -X "$1" "127.0.0.1:5107/api/$2" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' ${3:+-d "$3"}; echo; }
```

```bash
docker port supadupa-loadtest-loadtest-1
curl -s -o /dev/null -w '%{http_code}\n' 127.0.0.1:5107/api/load-tests
api GET load-tests
```

Expected: `8080/tcp -> 127.0.0.1:5107`; `401`; then `"state":"Off"` with 8 limits.

- [x] **Step 5: Real check: switch the stacks**

Tell the user first: all six APIs restart at least twice, and `sql-agency` too. Its data is kept.

```bash
api PUT load-test-mode '{"enabled":true}'
until api GET load-tests | grep -v '"state":"Changing"'; do sleep 3; done
docker inspect $(docker ps -q --filter name=supadupa-manufacturer --filter name=supadupa-agency) \
  --format '{{.Name}} cpus={{.HostConfig.NanoCpus}} memory={{.HostConfig.Memory}}'
seq 200 | xargs -P 20 -I{} curl -s -o /dev/null -w '%{http_code}\n' localhost:5102/api/catalog -H "Authorization: Bearer $TOKEN" | sort | uniq -c

api PUT load-test-mode/limits '{"limits":[{"name":"agency","cpus":2,"memoryMb":512},{"name":"sql-agency","cpus":4,"memoryMb":2048}]}'
until api GET load-tests | grep -v '"state":"Changing"'; do sleep 3; done
docker inspect $(docker ps -q --filter name=supadupa-manufacturer --filter name=supadupa-agency) \
  --format '{{.Name}} cpus={{.HostConfig.NanoCpus}} memory={{.HostConfig.Memory}}'

api PUT load-test-mode '{"enabled":false}'
until api GET load-tests | grep -v '"state":"Changing"'; do sleep 3; done
docker inspect $(docker ps -q --filter name=supadupa-manufacturer --filter name=supadupa-agency) \
  --format '{{.Name}} cpus={{.HostConfig.NanoCpus}} memory={{.HostConfig.Memory}}'
```

Expected:
1. `"state":"On"`, the default limits (Agency `cpus=1000000000 memory=536870912`), and 200 times `200`, no `429`.
2. Agency `cpus=2000000000`, `sql-agency` `cpus=4000000000`, the others unchanged.
3. `"state":"Off"`, APIs `cpus=0 memory=0`, both database servers back to `cpus=2000000000 memory=2147483648`.

`docker ps --filter name=obs-` shows the same uptime as before: the monitoring wasn't touched.

- [x] **Step 6: Commit**

```bash
git add docker/loadtest src/Services/LoadTest/LoadTest.Api/Dockerfile SupaDupaDotNetBase.slnx
git commit -m "Run the LoadTest service in its own Docker stack" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
```

---

### Task 4: Run, follow and stop a load test

**Files:**
- Create: `src/Services/LoadTest/LoadTest.Api/Services/K6Container.cs`, `src/Services/LoadTest/LoadTest.Api/Services/LoadTestRunner.cs`, `src/Services/LoadTest/LoadTest.Api/Services/LoadTestMonitor.cs`
- Modify: `src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestsController.cs`, `src/Services/LoadTest/LoadTest.Api/Program.cs`
- Test: create `tests/IntegrationTests/LoadTestTests.cs`; modify `tests/IntegrationTests/LoadTestModeTests.cs`, `tests/IntegrationTests/Infrastructure/LoadTestFakes.cs`, `tests/IntegrationTests/Infrastructure/TestPlatform.cs`

**Interfaces:**
- Consumes: everything task 2 produces, the JSON line of task 1, the network of task 3.
- Produces:
  - `ILoadGenerator.StartAsync(LoadTestRecord)`, `ReadAsync(LoadTestRecord)`, `StopAsync()`, `ForceStopAsync()`, `RemoveAsync()`
  - `LoadTestRunner.StartAsync(int targetRate, int durationMinutes)`, `StopAsync(int id)`, `MonitorAsync()`
  - `POST /api/load-tests { targetRate, durationMinutes }`, `POST /api/load-tests/{id}/stop`
  - In the tests: `platform.LoadGenerator` with `Report(…)` and `End(…)`

**Owns:** `@BR-admin-load-test-011`, `@BR-admin-load-test-012`, `@BR-admin-load-test-013`, `@BR-admin-load-test-014`, `@BR-admin-load-test-015`, `@BR-admin-load-test-018`, `@BR-admin-load-test-019`, `@BR-admin-load-test-020`, `@BR-admin-load-test-022`, `@BR-admin-load-test-023`, `@BR-admin-load-test-024`, `@BR-admin-load-test-025`, `@BR-admin-load-test-027` | `@ADR-admin-load-test-004`, `@ADR-admin-load-test-005`, `@ADR-admin-load-test-008`

- [x] **Step 1: Write the failing tests**

Create `tests/IntegrationTests/LoadTestTests.cs`:

```csharp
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
```

Modify `tests/IntegrationTests/LoadTestModeTests.cs`:

```diff
--- a/tests/IntegrationTests/LoadTestModeTests.cs
+++ b/tests/IntegrationTests/LoadTestModeTests.cs
@@ -147,4 +147,5 @@ public class LoadTestModeTests
         Assert.That((await WaitForChangeAsync(api)).State, Is.EqualTo(ModeState.On));
 
+        platform.LoadGenerator.State = new GeneratorState(true);
         var store = platform.LoadTestApi.Services.GetService(typeof(LoadTestStore)) as LoadTestStore;
         var test = store!.Add(new LoadTestRecord { Status = LoadTestStatus.Running, DurationMinutes = 1, StartedAt = DateTime.UtcNow });
@@ -152,4 +153,5 @@ public class LoadTestModeTests
         Assert.That((await api.PutAsync<object>("api/load-test-mode/limits", Limit("agency", 2, 512))).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
 
+        platform.LoadGenerator.End(0);
         store.Update(test with { Status = LoadTestStatus.Completed });
         await SetLimitsAsync(api, Limit("agency", 2, 512));
```

Modify `tests/IntegrationTests/Infrastructure/LoadTestFakes.cs`:

```diff
--- a/tests/IntegrationTests/Infrastructure/LoadTestFakes.cs
+++ b/tests/IntegrationTests/Infrastructure/LoadTestFakes.cs
@@ -60,4 +60,56 @@ public sealed class FakeStacks : IStacks
 }
 
+/// <summary>A load generator that does what the test tells it to.</summary>
+public sealed class FakeLoadGenerator : ILoadGenerator
+{
+    public volatile GeneratorState? State;
+    public volatile LoadTestRecord? Started;
+    public string? FailStartWith { get; set; }
+    public int Starts;
+
+    public Task StartAsync(LoadTestRecord test)
+    {
+        Interlocked.Increment(ref Starts);
+        if (FailStartWith is { } message)
+        {
+            throw new DockerException(message);
+        }
+        Started = test;
+        State = new GeneratorState(true);
+        return Task.CompletedTask;
+    }
+
+    public Task<GeneratorState?> ReadAsync(LoadTestRecord test) => Task.FromResult(State);
+
+    /// <summary>Goes on after a stop request, until it is stopped by force.</summary>
+    public bool IgnoresStop { get; set; }
+
+    public int ForcedStops;
+
+    public Task StopAsync()
+    {
+        if (!IgnoresStop)
+        {
+            End(103);
+        }
+        return Task.CompletedTask;
+    }
+
+    public Task ForceStopAsync()
+    {
+        Interlocked.Increment(ref ForcedStops);
+        End(137);
+        return Task.CompletedTask;
+    }
+
+    public Task RemoveAsync() => Task.CompletedTask;
+
+    public void Report(long sent, long failed = 0, long droppedIterations = 0) =>
+        State = new GeneratorState(true, new LiveNumbers(sent, failed, droppedIterations));
+
+    public void End(int exitCode, GeneratorResult? result = null, string? problem = null) =>
+        State = new GeneratorState(false, ExitCode: exitCode, Result: result, Problem: problem);
+}
+
 /// <summary>Answers 401 like a running API, or refuses the connection for the silent ones.</summary>
 public sealed class SilentApiHandler(FakeStacks stacks) : HttpMessageHandler
```

Modify `tests/IntegrationTests/Infrastructure/TestPlatform.cs`:

```diff
--- a/tests/IntegrationTests/Infrastructure/TestPlatform.cs
+++ b/tests/IntegrationTests/Infrastructure/TestPlatform.cs
@@ -118,4 +118,5 @@ public sealed class TestPlatform : IAsyncDisposable
     public ManufacturerOutage ManufacturerOutage { get; } = new();
     public FakeStacks Stacks { get; } = new();
+    public FakeLoadGenerator LoadGenerator { get; } = new();
 
     public ApiClient Identity(string? token = null) => new(IdentityApi.CreateClient(), token);
@@ -155,4 +156,5 @@ public sealed class TestPlatform : IAsyncDisposable
         {
             services.AddSingleton<LoadTest.Api.Services.IStacks>(Stacks);
+            services.AddSingleton<LoadTest.Api.Services.ILoadGenerator>(LoadGenerator);
             services.AddHttpClient(LoadTest.Api.Services.ApiProbe.HttpClientName)
                 .ConfigurePrimaryHttpMessageHandler(() => new SilentApiHandler(Stacks));
```

- [x] **Step 2: Run them and see them fail**

```bash
dotnet test tests/IntegrationTests --filter "FullyQualifiedName~LoadTest"
```

Expected: FAIL to build, `ILoadGenerator` doesn't exist.

- [x] **Step 3: Run k6 in its own container**

Create `src/Services/LoadTest/LoadTest.Api/Services/K6Container.cs`:

```csharp
using System.Text.Json;
using Microsoft.Extensions.Options;
using Shared.Web.Extensions;

namespace LoadTest.Api.Services;

public sealed record LiveNumbers(long Sent, long Failed, long DroppedIterations);

public sealed record GeneratorResult(long Sent, long Failed, long DroppedIterations, IReadOnlyList<ResponseTime> ResponseTimes);

/// <summary>
/// The load generator of one test. While it runs, <see cref="Live"/> is null until the first request was sent.
/// Once it ended, <see cref="ExitCode"/> says how, and <see cref="Result"/> is null if it couldn't write one.
/// </summary>
public sealed record GeneratorState(bool Running, LiveNumbers? Live = null, int ExitCode = 0, GeneratorResult? Result = null, string? Problem = null);

public interface ILoadGenerator
{
    /// <summary>Throws <see cref="DockerException"/> when it can't start.</summary>
    Task StartAsync(LoadTestRecord test);

    /// <summary>Null when this test has no load generator.</summary>
    Task<GeneratorState?> ReadAsync(LoadTestRecord test);

    /// <summary>Asks it to stop and write its result. It may take a moment, or ignore it.</summary>
    Task StopAsync();

    Task ForceStopAsync();

    /// <summary>Removes a load generator that has ended.</summary>
    Task RemoveAsync();
}

/// <summary>Runs k6 in its own container.</summary>
public sealed class K6Container : ILoadGenerator
{
    private const string Image = "grafana/k6:2.4.0";
    private const string Name = "supadupa-load-generator";
    private const string Label = "supadupa.load-test";

    private readonly DockerCli _docker;
    private readonly HttpClient _k6;
    private readonly string _scripts;

    public K6Container(DockerCli docker, IHttpClientFactory httpClientFactory, IOptions<LoadTestOptions> options)
    {
        _docker = docker;
        _scripts = options.Value.ScriptsPath;
        _k6 = httpClientFactory.CreateClient();
        _k6.BaseAddress = new Uri($"http://{Name}:6565/");
        _k6.Timeout = TimeSpan.FromSeconds(3);
    }

    public async Task StartAsync(LoadTestRecord test)
    {
        // Without force: clears a leftover that ended, and leaves a running one alone, so the name stays taken.
        await RemoveAsync();

        // @ADR-admin-load-test-004 — its own container with 1 CPU. Docker refuses a second one with the same name.
        // @ADR-admin-load-test-008 — the unchanged image; the scripts are copied in.
        List<string> arguments =
        [
            "create", "--pull", "never", "--name", Name, "--label", $"{Label}={test.Id}",
            "--cpus", "1", "--memory", "1g",
            // k6 logs every failed request: cap the log.
            "--log-driver", "json-file", "--log-opt", "max-size=10m", "--log-opt", "max-file=2",
            "--network", "supadupa-loadtest_default"
        ];
        // @ADR-admin-load-test-005 — inside the stacks' networks, so requests skip Docker Desktop's port forwarding.
        foreach (var stack in StackService.Stacks)
        {
            arguments.AddRange(["--network", $"supadupa-{stack}_default"]);
        }
        foreach (var service in StackService.UnderTest)
        {
            arguments.AddRange(["-e", $"{service.Variable}_URL={service.InternalUrl}"]);
        }
        arguments.AddRange(["-e", $"RATE={test.TargetRate}", "-e", $"DURATION={test.DurationMinutes}m"]);
        arguments.AddRange([Image, "run", "--quiet", "--address", "0.0.0.0:6565", "/scripts/load-test.js"]);

        await _docker.RunOrThrowAsync(arguments);
        try
        {
            await _docker.RunOrThrowAsync(["cp", $"{_scripts}/.", $"{Name}:/scripts"]);
            await _docker.RunOrThrowAsync(["start", Name]);
        }
        catch (DockerException)
        {
            await RemoveAsync();
            throw;
        }
    }

    public async Task<GeneratorState?> ReadAsync(LoadTestRecord test)
    {
        var inspect = await _docker.RunAsync(["container", "inspect", Name]);
        if (inspect.ExitCode != 0)
        {
            return inspect.Errors.Contains("no such container", StringComparison.OrdinalIgnoreCase)
                ? null
                : throw new DockerException($"Docker: {inspect.LastErrorLine}");
        }

        using var json = JsonDocument.Parse(inspect.Output);
        var container = json.RootElement[0];
        var state = container.GetProperty("State");
        var labels = container.GetProperty("Config").GetProperty("Labels");
        if (!labels.TryGetProperty(Label, out var id) || id.GetString() != test.Id.ToString() || state.GetProperty("Status").GetString() == "created")
        {
            return null;
        }
        if (state.GetProperty("Running").GetBoolean())
        {
            return new GeneratorState(true, await ReadLiveAsync());
        }

        var logs = await _docker.RunAsync(["logs", "--tail", "50", Name]);
        var lastErrors = logs.Errors.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3);
        return new GeneratorState(
            false,
            ExitCode: state.GetProperty("ExitCode").GetInt32(),
            Result: ParseResult(logs.Output),
            Problem: state.GetProperty("OOMKilled").GetBoolean() ? "The load generator ran out of memory." : string.Join(" ", lastErrors));
    }

    public async Task StopAsync()
    {
        try
        {
            using var response = await _k6.PatchAsJsonAsync("v1/status", new { data = new { type = "status", id = "default", attributes = new { stopped = true } } });
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            await ForceStopAsync();
        }
    }

    public Task ForceStopAsync() => _docker.RunAsync(["kill", Name]);

    public Task RemoveAsync() => _docker.RunAsync(["rm", Name]);

    private async Task<LiveNumbers?> ReadLiveAsync()
    {
        try
        {
            return ParseLive(await _k6.GetStringAsync("v1/metrics"));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>Reads k6's answer to GET /v1/metrics.</summary>
    public static LiveNumbers? ParseLive(string metricsJson)
    {
        using var json = JsonDocument.Parse(metricsJson);
        var samples = json.RootElement.GetProperty("data").EnumerateArray()
            .ToDictionary(m => m.GetProperty("id").GetString()!, m => m.GetProperty("attributes").GetProperty("sample"));
        double Value(string metric, string field) =>
            samples.TryGetValue(metric, out var sample) && sample.TryGetProperty(field, out var value) ? value.GetDouble() : 0;

        // {scenario:stress} leaves out the requests that create the accounts.
        var sent = (long)Value("http_reqs{scenario:stress}", "count");
        return sent == 0
            ? null
            : new LiveNumbers(sent, (long)Math.Round(Value("http_req_failed{scenario:stress}", "rate") * sent), (long)Value("dropped_iterations", "count"));
    }

    /// <summary>Finds the line of JSON that load-test.js writes at the end.</summary>
    public static GeneratorResult? ParseResult(string output)
    {
        var line = output.Split('\n', StringSplitOptions.TrimEntries).LastOrDefault(l => l.StartsWith("{\"sent\"", StringComparison.Ordinal));
        return line == null ? null : JsonSerializer.Deserialize<GeneratorResult>(line, ServiceDefaultsExtensions.JsonOptions);
    }
}
```

- [x] **Step 4: Add the rules, the background check and the endpoints**

Create `src/Services/LoadTest/LoadTest.Api/Services/LoadTestRunner.cs`:

```csharp
using Microsoft.Extensions.Options;
using Shared.Application.Exceptions;

namespace LoadTest.Api.Services;

/// <summary>Starts, follows and stops load tests.</summary>
public sealed class LoadTestRunner
{
    /// <summary>
    /// k6 counts dropped iterations, not requests. REQUESTS_PER_ITERATION in stress.js, at its default WRITE_RATIO.
    /// </summary>
    private const double RequestsPerIteration = 1.24;

    private static readonly TimeSpan RateWindow = TimeSpan.FromSeconds(5);

    /// <summary>On top of its duration: up to 2 minutes to create accounts, 30 seconds for the last answers, and some room.</summary>
    private static readonly TimeSpan ExtraTime = TimeSpan.FromMinutes(4);

    private readonly ModeSwitch _mode;
    private readonly ApiProbe _probe;
    private readonly ILoadGenerator _generator;
    private readonly LoadTestStore _store;
    private readonly ControlLock _lock;
    private readonly TimeSpan _stopWait;
    private readonly ILogger<LoadTestRunner> _logger;

    // Recent (time, sent) pairs of the running test, for the live rate.
    private readonly Queue<(DateTime At, long Sent)> _samples = new();

    public LoadTestRunner(
        ModeSwitch mode, ApiProbe probe, ILoadGenerator generator, LoadTestStore store, ControlLock controlLock, IOptions<LoadTestOptions> options, ILogger<LoadTestRunner> logger)
    {
        _mode = mode;
        _probe = probe;
        _generator = generator;
        _store = store;
        _lock = controlLock;
        _stopWait = options.Value.StopWait;
        _logger = logger;
    }

    public Task<LoadTestRecord> StartAsync(int targetRate, int durationMinutes) => _lock.RunAsync(async () =>
    {
        // @BR-admin-load-test-015 — decided under the lock, so two starts at the same moment can't both pass.
        if (_store.Active != null)
        {
            throw new BusinessLogicException("A load test is already running.");
        }

        // @BR-admin-load-test-011
        var mode = await _mode.GetAsync();
        if (mode.State != ModeState.On)
        {
            throw new BusinessLogicException(mode.State switch
            {
                ModeState.Off => "Load-test mode is off. Turn it on first.",
                ModeState.Changing => "Load-test mode is still changing. Wait until it is on.",
                _ => $"Load-test mode is incomplete. {mode.Problem}"
            });
        }

        // @BR-admin-load-test-012
        var silent = await _probe.FindSilentAsync(StackService.UnderTest, TimeSpan.Zero);
        if (silent.Count > 0)
        {
            throw new BusinessLogicException($"No answer from {string.Join(", ", silent.Select(s => s.DisplayName))}.");
        }

        _samples.Clear();
        var test = _store.Add(new LoadTestRecord
        {
            Status = LoadTestStatus.Preparing,
            TargetRate = targetRate,
            DurationMinutes = durationMinutes,
            // @BR-admin-load-test-024 — a copy, so a later change of the limits doesn't change this result.
            Limits = mode.Limits,
            StartedAt = DateTime.UtcNow
        });
        _logger.LogInformation("Load test {Id} starts: {Rate} requests/s for {Minutes} min", test.Id, targetRate, durationMinutes);

        try
        {
            await _generator.StartAsync(test);
        }
        catch (DockerException ex)
        {
            test = await FinishAsync(test, LoadTestStatus.Failed, ex.Message, null);
        }
        return test;
    });

    // @BR-admin-load-test-018
    public Task<LoadTestRecord> StopAsync(int id) => _lock.RunAsync(async () =>
    {
        var test = _store.All.FirstOrDefault(t => t.Id == id) ?? throw new KeyNotFoundException();
        if (test.IsActive)
        {
            test = test with { StopRequestedAt = test.StopRequestedAt ?? DateTime.UtcNow };
            _store.Update(test);
            await _generator.StopAsync();
        }
        // Already ended by itself: it stays what it is.
        return test;
    });

    /// <summary>Called every few seconds, whether or not anyone is looking.</summary>
    // @BR-admin-load-test-019 — nothing here depends on a page or a login.
    public Task MonitorAsync() => _lock.RunAsync(async () =>
    {
        if (_store.Active is not { } test)
        {
            return false;
        }

        var generator = await _generator.ReadAsync(test);
        if (generator == null)
        {
            // @BR-admin-load-test-023 — for example after the computer restarted.
            await FinishAsync(test, LoadTestStatus.Failed, "The load generator is gone.", null);
        }
        else if (generator.Running)
        {
            // @BR-admin-load-test-020 — failed requests are only counted. They never end the test.
            if (generator.Live is { } live)
            {
                _store.Update(WithLiveNumbers(test, live));
            }
            // Tried again at every check until it works.
            if (IsOverdue(test) || DateTime.UtcNow - test.StopRequestedAt > _stopWait)
            {
                _logger.LogWarning("Load test {Id}: stopping the load generator by force", test.Id);
                await _generator.ForceStopAsync();
            }
        }
        else
        {
            var (status, reason) = Judge(test, generator);
            await FinishAsync(test, status, reason, generator.Result);
        }
        return true;
    });

    private static bool IsOverdue(LoadTestRecord test) => DateTime.UtcNow - test.StartedAt > TimeSpan.FromMinutes(test.DurationMinutes) + ExtraTime;

    private static (LoadTestStatus, string?) Judge(LoadTestRecord test, GeneratorState generator) => generator.ExitCode switch
    {
        // @BR-admin-load-test-022 — 99 only means that a target such as "p95 under 1 s" was missed.
        0 or 99 => (LoadTestStatus.Completed, null),
        103 => (LoadTestStatus.Stopped, null),
        _ when test.StopRequested => (LoadTestStatus.Stopped, null),
        // @BR-admin-load-test-023
        _ when IsOverdue(test) => (LoadTestStatus.Failed, "The load generator did not end in time."),
        _ => (LoadTestStatus.Failed, string.IsNullOrWhiteSpace(generator.Problem) ? $"The load generator stopped with code {generator.ExitCode}." : generator.Problem)
    };

    private LoadTestRecord WithLiveNumbers(LoadTestRecord test, LiveNumbers live)
    {
        var now = DateTime.UtcNow;
        var since = test.RunningSince ?? now;

        _samples.Enqueue((now, live.Sent));
        while (_samples.Count > 2 && now - _samples.Peek().At > RateWindow)
        {
            _samples.Dequeue();
        }
        var (oldestAt, oldestSent) = _samples.Peek();
        var seconds = (now - oldestAt).TotalSeconds;

        return test with
        {
            Status = LoadTestStatus.Running,
            RunningSince = since,
            ElapsedSeconds = Math.Min((now - since).TotalSeconds, test.DurationMinutes * 60),
            Sent = live.Sent,
            Failed = live.Failed,
            Dropped = ToRequests(live.DroppedIterations),
            ReachedRate = seconds > 0 ? (live.Sent - oldestSent) / seconds : 0
        };
    }

    private async Task<LoadTestRecord> FinishAsync(LoadTestRecord test, LoadTestStatus status, string? reason, GeneratorResult? result)
    {
        var now = DateTime.UtcNow;
        var elapsed = status switch
        {
            LoadTestStatus.Completed => test.DurationMinutes * 60,
            LoadTestStatus.Stopped when test.RunningSince is { } since => Math.Min((now - since).TotalSeconds, test.DurationMinutes * 60),
            // It may have died long before this check, for example when the computer restarted.
            _ => test.ElapsedSeconds
        };

        test = test with { Status = status, Reason = reason, EndedAt = now, ElapsedSeconds = elapsed };
        if (result != null)
        {
            // @BR-admin-load-test-025 — two numbers, never added together.
            test = test with
            {
                Sent = result.Sent,
                Failed = result.Failed,
                Dropped = ToRequests(result.DroppedIterations),
                ResponseTimes = result.ResponseTimes
            };
        }
        test = test with { ReachedRate = elapsed > 0 ? test.Sent / elapsed : 0 };

        _store.Update(test);
        await _generator.RemoveAsync();
        _logger.LogInformation("Load test {Id} ended: {Status} {Reason}", test.Id, status, reason);
        return test;
    }

    private static long ToRequests(long iterations) => (long)Math.Round(iterations * RequestsPerIteration);
}
```

Create `src/Services/LoadTest/LoadTest.Api/Services/LoadTestMonitor.cs`:

```csharp
using Microsoft.Extensions.Options;

namespace LoadTest.Api.Services;

/// <summary>Follows the running load test in the background.</summary>
public sealed class LoadTestMonitor : BackgroundService
{
    private readonly LoadTestRunner _runner;
    private readonly TimeSpan _interval;
    private readonly ILogger<LoadTestMonitor> _logger;

    public LoadTestMonitor(LoadTestRunner runner, IOptions<LoadTestOptions> options, ILogger<LoadTestMonitor> logger)
    {
        _runner = runner;
        _interval = options.Value.MonitorInterval;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await _runner.MonitorAsync();
            }
            catch (Exception ex)
            {
                // Docker may be briefly unavailable. The next tick looks again.
                _logger.LogWarning(ex, "Could not check the running load test");
            }
        }
    }
}
```

Modify `src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestsController.cs`:

```diff
--- a/src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestsController.cs
+++ b/src/Services/LoadTest/LoadTest.Api/Controllers/LoadTestsController.cs
@@ -1,2 +1,3 @@
+using System.ComponentModel.DataAnnotations;
 using LoadTest.Api.Services;
 using Microsoft.AspNetCore.Authorization;
@@ -15,4 +16,16 @@ public class OverviewDto
 }
 
+public class StartLoadTestRequest
+{
+    /// <summary>Requests per second.</summary>
+    // @BR-admin-load-test-013
+    [Range(1, 1000)]
+    public int TargetRate { get; set; }
+
+    // @BR-admin-load-test-014
+    [Range(1, 60)]
+    public int DurationMinutes { get; set; }
+}
+
 // @BR-admin-load-test-001
 [Route("api/load-tests")]
@@ -22,9 +35,11 @@ public class LoadTestsController : ApiControllerBase
     private readonly ModeSwitch _mode;
     private readonly LoadTestStore _store;
+    private readonly LoadTestRunner _runner;
 
-    public LoadTestsController(ModeSwitch mode, LoadTestStore store)
+    public LoadTestsController(ModeSwitch mode, LoadTestStore store, LoadTestRunner runner)
     {
         _mode = mode;
         _store = store;
+        _runner = runner;
     }
 
@@ -34,3 +49,21 @@ public class LoadTestsController : ApiControllerBase
     public async Task<IActionResult> Get() =>
         Success(new OverviewDto { Mode = await _mode.GetAsync(), Tests = _store.All }, "Load tests retrieved successfully");
+
+    /// <summary>Starts a load test and answers at once. It goes on without the page.</summary>
+    [HttpPost]
+    [ProducesResponseType(typeof(ApiResponse<LoadTestRecord>), StatusCodes.Status202Accepted)]
+    public async Task<IActionResult> Start([FromBody] StartLoadTestRequest request)
+    {
+        var test = await _runner.StartAsync(request.TargetRate, request.DurationMinutes);
+        return Accepted(ApiResponse<LoadTestRecord>.SuccessResponse(test, $"Load test {test.Id} started"));
+    }
+
+    /// <summary>Stops a running load test. One that has already ended stays as it is.</summary>
+    [HttpPost("{id:int}/stop")]
+    [ProducesResponseType(typeof(ApiResponse<LoadTestRecord>), StatusCodes.Status202Accepted)]
+    public async Task<IActionResult> Stop(int id)
+    {
+        var test = await _runner.StopAsync(id);
+        return Accepted(ApiResponse<LoadTestRecord>.SuccessResponse(test, $"Load test {test.Id} is stopping"));
+    }
 }
```

Modify `src/Services/LoadTest/LoadTest.Api/Program.cs`:

```diff
--- a/src/Services/LoadTest/LoadTest.Api/Program.cs
+++ b/src/Services/LoadTest/LoadTest.Api/Program.cs
@@ -15,4 +15,7 @@ builder.Services.AddSingleton<ModeSwitch>();
 builder.Services.AddSingleton<ApiProbe>();
 builder.Services.AddHttpClient(ApiProbe.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(3));
+builder.Services.AddSingleton<ILoadGenerator, K6Container>();
+builder.Services.AddSingleton<LoadTestRunner>();
+builder.Services.AddHostedService<LoadTestMonitor>();
 
 var app = builder.Build();
```

- [x] **Step 5: Run the tests and see them pass**

```bash
dotnet test tests/IntegrationTests --filter "FullyQualifiedName~LoadTest"
```

Expected: PASS, 37 tests.

- [x] **Step 6: Real check: a full test, a stopped test and a crash**

```bash
# ADMIN_USERNAME and ADMIN_PASSWORD: the admin login of the Lab page. Its defaults are in docker/manufacturer/docker-compose.yml.
TOKEN=$(curl -s localhost:5101/api/auth/login -H 'Content-Type: application/json' \
  -d "{\"username\":\"$ADMIN_USERNAME\",\"password\":\"$ADMIN_PASSWORD\"}" | python -c "import json,sys; print(json.load(sys.stdin)['data']['token'])")
api() { curl -s -X "$1" "127.0.0.1:5107/api/$2" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' ${3:+-d "$3"}; echo; }
```

```bash
docker compose -f docker/loadtest/docker-compose.yml up --build -d
wait_for() { until api GET load-tests | grep -q "$1"; do sleep 2; done; }
latest() { api GET load-tests | python -c "import json,sys; t=json.load(sys.stdin)['data']['tests'][0]; print({k:t[k] for k in ('id','status','reason','elapsedSeconds','targetRate','reachedRate','sent','failed','dropped')}); print(t['responseTimes'][:3])"; }
api PUT load-test-mode '{"enabled":true}'; wait_for '"state":"On"'

# 1. Runs to the end
api POST load-tests '{"targetRate":20,"durationMinutes":1}'; sleep 30; latest
docker inspect supadupa-load-generator --format 'cpus={{.HostConfig.NanoCpus}} memory={{.HostConfig.Memory}}'
sleep 50; latest

# 2. Stopped, while Agency is down
api POST load-tests '{"targetRate":20,"durationMinutes":5}'; sleep 20
docker compose -f docker/agency/docker-compose.yml stop agency; sleep 20; latest
ID=$(api GET load-tests | python -c "import json,sys; print(json.load(sys.stdin)['data']['tests'][0]['id'])")
api POST "load-tests/$ID/stop" '{}'; sleep 10; latest
docker compose -f docker/agency/docker-compose.yml start agency; wait_for '"state":"On"'; sleep 5

# 3. The load generator dies
api POST load-tests '{"targetRate":20,"durationMinutes":5}'; sleep 20
docker kill supadupa-load-generator; sleep 5; latest
```

Expected:
1. After 30 s `Running` with a reached rate near 20 and `cpus=1000000000 memory=1073741824`. Then `Completed`, about 1,200 sent, 0 failed, and response times above 0.
2. `Running` with a growing number of failed requests while Agency is down, then `Stopped` with its numbers kept.
3. `Failed` with a reason, and its last numbers kept.

Then ask the user whether to run one test at the highest rate. It adds about 12,000 new records that stay in the databases:

```bash
api POST load-tests '{"targetRate":1000,"durationMinutes":1}'; sleep 100; latest
docker exec supadupa-loadtest-loadtest-1 docker ps -a --filter name=supadupa-load-generator
```

Expected: `Completed`, not `Failed` with "ran out of memory", and no load generator left. Many dropped requests are fine here: that is the limit of the APIs. If it ran out of memory, tell the user.

Compare the first result with k6's own numbers: start another 1-minute test, run `docker logs -f supadupa-load-generator 2>/dev/null` during it, and check that the JSON line it ends with shows the same `sent` and `failed` as `latest`.

Turn the mode off again: `api PUT load-test-mode '{"enabled":false}'`.

- [x] **Step 7: Commit**

```bash
git add src/Services/LoadTest tests/IntegrationTests
git commit -m "Run, follow and stop load tests from the LoadTest service" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
```

---

### Task 5: Say whether a vehicle sync ran

**Files:**
- Create: `src/Services/LoadTest/LoadTest.Api/Services/SyncCheck.cs`
- Modify: `src/Services/Sync/Sync.Api/Controllers/SyncController.cs`, `src/Services/LoadTest/LoadTest.Api/Services/LoadTestRunner.cs`, `src/Services/LoadTest/LoadTest.Api/Program.cs`
- Test: modify `tests/IntegrationTests/LoadTestTests.cs`, `tests/IntegrationTests/Infrastructure/TestPlatform.cs`

**Interfaces:**
- Consumes: `LoadTestRunner` of task 4, `ServiceTokenHandler` and `CallAsync` from `src/Shared/Shared.Web`.
- Produces: `SyncCheck.Judge(runs, start, end)` and `SyncCheck.RanBetweenAsync(DateTime start, DateTime end)` → `SyncRan.Yes | No | Unknown`, stored in `LoadTestRecord.SyncRan`.

**Owns:** `@BR-admin-load-test-021`, `@BR-admin-load-test-026`

- [x] **Step 1: Write the failing tests**

Modify `tests/IntegrationTests/LoadTestTests.cs`:

```diff
--- a/tests/IntegrationTests/LoadTestTests.cs
+++ b/tests/IntegrationTests/LoadTestTests.cs
@@ -3,4 +3,6 @@ using IntegrationTests.Infrastructure;
 using LoadTest.Api.Controllers;
 using LoadTest.Api.Services;
+using Sync.Api.Controllers;
+using Sync.Api.Data;
 
 namespace IntegrationTests;
@@ -233,4 +235,69 @@ public class LoadTestTests
     }
 
+    // @BR-admin-load-test-026
+    [Test]
+    public async Task The_result_says_whether_a_sync_ran()
+    {
+        var sync = _platform.SyncService(_api.Token);
+        await sync.PostAsync<SyncRun>("api/sync/run", new { });
+        await Task.Delay(50);
+
+        Assert.That(await RunAsync(() => Task.CompletedTask), Is.EqualTo(SyncRan.No), "only a sync before the test");
+        Assert.That(await RunAsync(() => sync.PostAsync<SyncRun>("api/sync/run", new { })), Is.EqualTo(SyncRan.Yes));
+
+        await _platform.SyncApi.DisposeAsync();
+        Assert.That(await RunAsync(() => Task.CompletedTask), Is.EqualTo(SyncRan.Unknown));
+
+        async Task<SyncRan> RunAsync(Func<Task> during)
+        {
+            await StartAsync(100, 1);
+            await during();
+            _platform.LoadGenerator.End(0, Result);
+            return (await WaitForAsync(t => !t.IsActive)).SyncRan;
+        }
+    }
+
+    // @BR-admin-load-test-026 — the test runs from minute 10 to minute 11.
+    [TestCase("8-9", SyncRan.No)]
+    [TestCase("12-13", SyncRan.No)]
+    [TestCase("9-10.5", SyncRan.Yes)]
+    [TestCase("10.5-12", SyncRan.Yes)]
+    [TestCase("9-12", SyncRan.Yes)]
+    [TestCase("10.5-", SyncRan.Yes)]
+    [TestCase("9-", SyncRan.Unknown)] // Still busy, or stuck since Sync was restarted (known problem 15).
+    [TestCase("2-,8-9", SyncRan.No)] // Stuck: a later sync ran since.
+    [TestCase("", SyncRan.No)]
+    public void A_sync_counts_when_it_overlaps_the_test(string syncs, SyncRan expected)
+    {
+        var zero = new DateTime(2026, 12, 28, 8, 0, 0, DateTimeKind.Utc);
+        DateTime At(string minute) => zero.AddMinutes(double.Parse(minute, System.Globalization.CultureInfo.InvariantCulture));
+        var runs = syncs.Split(',', StringSplitOptions.RemoveEmptyEntries)
+            .Select(s => s.Split('-'))
+            .Select(s => new SyncRunInfo(At(s[0]), s[1] == "" ? null : At(s[1])))
+            .ToList();
+
+        Assert.That(SyncCheck.Judge(runs, At("10"), At("11")), Is.EqualTo(expected));
+    }
+
+    // @BR-admin-load-test-021
+    [Test]
+    public async Task The_scheduled_sync_keeps_running_during_a_test()
+    {
+        await using var platform = new TestPlatform(syncInterval: "00:00:01");
+        var token = await platform.LoginAsAdminAsync();
+        var api = platform.LoadTests(token);
+        var sync = platform.SyncService(token);
+        await LoadTestModeTests.SwitchAsync(api, true);
+        await sync.GetAsync<SyncStatusDto>("api/sync"); // Starts the Sync service, and with it the schedule.
+
+        await api.PostAsync<LoadTestRecord>("api/load-tests", new { targetRate = 100, durationMinutes = 1 });
+        var before = (await sync.GetAsync<SyncStatusDto>("api/sync")).Data.RecentRuns.Count;
+
+        Assert.That(
+            async () => (await sync.GetAsync<SyncStatusDto>("api/sync")).Data.RecentRuns.Count(r => r.Trigger == SyncTrigger.Schedule),
+            Is.GreaterThan(before).After(10_000, 100));
+        Assert.That((await api.GetAsync<OverviewDto>("api/load-tests")).Data.Tests[0].IsActive, Is.True);
+    }
+
     // @BR-admin-load-test-025
     [Test]
```

Modify `tests/IntegrationTests/Infrastructure/TestPlatform.cs`:

```diff
--- a/tests/IntegrationTests/Infrastructure/TestPlatform.cs
+++ b/tests/IntegrationTests/Infrastructure/TestPlatform.cs
@@ -146,5 +146,6 @@ public sealed class TestPlatform : IAsyncDisposable
             ["LoadTest:MonitorInterval"] = "00:00:00.050",
             ["LoadTest:AnswerWait"] = "00:00:00",
-            ["LoadTest:StopWait"] = "00:00:00.200"
+            ["LoadTest:StopWait"] = "00:00:00.200",
+            ["Services:Sync:BaseUrl"] = "http://sync.test"
         };
         foreach (var api in LoadTest.Api.Services.StackService.Apis)
@@ -159,4 +160,6 @@ public sealed class TestPlatform : IAsyncDisposable
             services.AddHttpClient(LoadTest.Api.Services.ApiProbe.HttpClientName)
                 .ConfigurePrimaryHttpMessageHandler(() => new SilentApiHandler(Stacks));
+            services.AddHttpClient(LoadTest.Api.Services.SyncCheck.HttpClientName)
+                .ConfigurePrimaryHttpMessageHandler(() => SyncApi.Server.CreateHandler());
         });
     }
```

- [x] **Step 2: Run them and see them fail**

```bash
dotnet test tests/IntegrationTests --filter "FullyQualifiedName~LoadTest"
```

Expected: FAIL to build, `SyncCheck` doesn't exist.

- [x] **Step 3: Ask Sync when a load test ends**

Create `src/Services/LoadTest/LoadTest.Api/Services/SyncCheck.cs`:

```csharp
using Shared.Web.Http;

namespace LoadTest.Api.Services;

public sealed record SyncRunInfo(DateTime StartedAt, DateTime? FinishedAt);

public sealed record SyncStatusInfo(IReadOnlyList<SyncRunInfo> RecentRuns);

/// <summary>Asks the Sync service whether a vehicle sync ran during a load test.</summary>
public sealed class SyncCheck
{
    public const string HttpClientName = "sync";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SyncCheck> _logger;

    public SyncCheck(IHttpClientFactory httpClientFactory, ILogger<SyncCheck> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    // @BR-admin-load-test-026
    public async Task<SyncRan> RanBetweenAsync(DateTime start, DateTime end)
    {
        try
        {
            var status = await _httpClientFactory.CreateClient(HttpClientName).CallAsync<SyncStatusInfo>("Sync", HttpMethod.Get, "api/sync");
            return status.IsFailure ? SyncRan.Unknown : Judge(status.Value.RecentRuns, start, end);
        }
        catch (Exception ex)
        {
            // Whatever went wrong: a load test must end, with or without this answer.
            _logger.LogWarning(ex, "Could not ask Sync whether a sync ran");
            return SyncRan.Unknown;
        }
    }

    public static SyncRan Judge(IReadOnlyList<SyncRunInfo> runs, DateTime start, DateTime end)
    {
        if (runs.Any(r => r.StartedAt <= end && (r.FinishedAt >= start || (r.FinishedAt == null && r.StartedAt >= start))))
        {
            return SyncRan.Yes;
        }

        // Unfinished and older than the test: still busy, or stuck because Sync was restarted (known problem 15).
        // A later sync shows that it is stuck. Without one, nobody can tell.
        var latest = runs.MaxBy(r => r.StartedAt);
        return latest != null && latest.FinishedAt == null && latest.StartedAt < start ? SyncRan.Unknown : SyncRan.No;
    }
}
```

Modify `src/Services/Sync/Sync.Api/Controllers/SyncController.cs`:

```diff
--- a/src/Services/Sync/Sync.Api/Controllers/SyncController.cs
+++ b/src/Services/Sync/Sync.Api/Controllers/SyncController.cs
@@ -22,5 +22,5 @@ public class SyncStatusDto
 
 [Route("api/sync")]
-[Authorize(Roles = Roles.Admin)]
+[Authorize(Roles = $"{Roles.Admin},{Roles.Service}")]
 public class SyncController : ApiControllerBase
 {
@@ -38,4 +38,5 @@ public class SyncController : ApiControllerBase
     }
 
+    /// <summary>Also read by the LoadTest service, to tell whether a sync ran during a load test.</summary>
     [HttpGet]
     [ProducesResponseType(typeof(ApiResponse<SyncStatusDto>), StatusCodes.Status200OK)]
@@ -54,4 +55,5 @@ public class SyncController : ApiControllerBase
     /// <summary>Syncs now and answers when the sync has ended, whether or not the scheduled job is on.</summary>
     [HttpPost("run")]
+    [Authorize(Roles = Roles.Admin)]
     [ProducesResponseType(typeof(ApiResponse<SyncRun>), StatusCodes.Status200OK)]
     public async Task<IActionResult> Run()
@@ -63,4 +65,5 @@ public class SyncController : ApiControllerBase
     /// <summary>Turns the scheduled job on. The next sync starts at the next interval.</summary>
     [HttpPost("start")]
+    [Authorize(Roles = Roles.Admin)]
     [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
     public IActionResult Start()
@@ -72,4 +75,5 @@ public class SyncController : ApiControllerBase
     /// <summary>Turns the scheduled job off. A sync in progress ends after its current batch.</summary>
     [HttpPost("stop")]
+    [Authorize(Roles = Roles.Admin)]
     [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
     public IActionResult Stop()
```

Modify `src/Services/LoadTest/LoadTest.Api/Services/LoadTestRunner.cs`:

```diff
--- a/src/Services/LoadTest/LoadTest.Api/Services/LoadTestRunner.cs
+++ b/src/Services/LoadTest/LoadTest.Api/Services/LoadTestRunner.cs
@@ -22,4 +22,5 @@ public sealed class LoadTestRunner
     private readonly LoadTestStore _store;
     private readonly ControlLock _lock;
+    private readonly SyncCheck _syncCheck;
     private readonly TimeSpan _stopWait;
     private readonly ILogger<LoadTestRunner> _logger;
@@ -29,5 +30,5 @@ public sealed class LoadTestRunner
 
     public LoadTestRunner(
-        ModeSwitch mode, ApiProbe probe, ILoadGenerator generator, LoadTestStore store, ControlLock controlLock, IOptions<LoadTestOptions> options, ILogger<LoadTestRunner> logger)
+        ModeSwitch mode, ApiProbe probe, ILoadGenerator generator, LoadTestStore store, ControlLock controlLock, SyncCheck syncCheck, IOptions<LoadTestOptions> options, ILogger<LoadTestRunner> logger)
     {
         _mode = mode;
@@ -36,4 +37,5 @@ public sealed class LoadTestRunner
         _store = store;
         _lock = controlLock;
+        _syncCheck = syncCheck;
         _stopWait = options.Value.StopWait;
         _logger = logger;
@@ -202,5 +204,6 @@ public sealed class LoadTestRunner
             };
         }
-        test = test with { ReachedRate = elapsed > 0 ? test.Sent / elapsed : 0 };
+        // @BR-admin-load-test-021 — the sync schedule is left alone. The result only says whether a sync ran.
+        test = test with { ReachedRate = elapsed > 0 ? test.Sent / elapsed : 0, SyncRan = await _syncCheck.RanBetweenAsync(test.StartedAt, now) };
 
         _store.Update(test);
```

Modify `src/Services/LoadTest/LoadTest.Api/Program.cs`:

```diff
--- a/src/Services/LoadTest/LoadTest.Api/Program.cs
+++ b/src/Services/LoadTest/LoadTest.Api/Program.cs
@@ -1,4 +1,5 @@
 using LoadTest.Api.Services;
 using Shared.Web.Extensions;
+using Shared.Web.Security;
 
 const string ServiceTitle = "Load test API";
@@ -18,4 +19,10 @@ builder.Services.AddSingleton<ILoadGenerator, K6Container>();
 builder.Services.AddSingleton<LoadTestRunner>();
 builder.Services.AddHostedService<LoadTestMonitor>();
+builder.Services.AddSingleton<SyncCheck>();
+builder.Services.AddHttpClient(SyncCheck.HttpClientName, (sp, client) =>
+{
+    client.BaseAddress = new Uri(sp.GetRequiredService<IConfiguration>()["Services:Sync:BaseUrl"]!);
+    client.Timeout = TimeSpan.FromSeconds(5);
+}).AddHttpMessageHandler<ServiceTokenHandler>();
 
 var app = builder.Build();
```

- [x] **Step 4: Run all integration tests and see them pass**

Sync changed too, so run all of them.

```bash
dotnet test tests/IntegrationTests
```

Expected: PASS, 90 tests.

- [x] **Step 5: Real check**

Build both images. Turning the mode on then starts the new Sync.

```bash
docker compose -f docker/agency/docker-compose.yml build sync
docker compose -f docker/loadtest/docker-compose.yml up --build -d
```

With `api` and `wait_for` from task 4, step 6: turn the mode on, start a 1-minute test at 20 requests per second, press **Sync now** on the Lab page during it, and wait for the end. Expected: `"syncRan":"Yes"`. Turn the mode off again.

- [x] **Step 6: Commit**

```bash
git add src/Services/LoadTest src/Services/Sync tests/IntegrationTests
git commit -m "Record whether a vehicle sync ran during a load test" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
```

---

### Task 6: [UI] Load tests tab

Screen: **Load tests**, the third tab of the Lab page (tech-design, section "UI design"). There is no design link; it follows the existing Lab page.

**Files:**
- Create: `src/Frontend/src/app/pages/lab/load-tests.ts`, `src/Frontend/src/app/pages/lab/load-tests.html`
- Modify: `src/Frontend/proxy.conf.json`, `src/Frontend/src/app/core/config.service.ts`, `src/Frontend/src/app/core/models.ts`, `src/Frontend/src/app/core/api.service.ts`, `src/Frontend/src/app/pages/account/account.html`, `src/Frontend/src/app/pages/lab/lab.ts`, `src/Frontend/src/app/pages/lab/lab.html`

**Interfaces:**
- Consumes: `GET/POST /api/load-tests`, `POST /api/load-tests/{id}/stop`, `PUT /api/load-test-mode`, `PUT /api/load-test-mode/limits` of tasks 2, 4 and 5.
- Produces: `<app-load-tests />`.

**Owns:** `@BR-admin-load-test-017`

The Angular app has no unit tests, so this task is checked by building it and by looking at it.

- [ ] **Step 1: Add the address, the types and the calls**

Modify `src/Frontend/proxy.conf.json`:

```diff
--- a/src/Frontend/proxy.conf.json
+++ b/src/Frontend/proxy.conf.json
@@ -29,4 +29,9 @@
     "pathRewrite": { "^/svc/payment": "" },
     "changeOrigin": true
+  },
+  "/svc/loadtest": {
+    "target": "http://127.0.0.1:5107",
+    "pathRewrite": { "^/svc/loadtest": "" },
+    "changeOrigin": true
   }
 }
```

Modify `src/Frontend/src/app/core/config.service.ts`:

```diff
--- a/src/Frontend/src/app/core/config.service.ts
+++ b/src/Frontend/src/app/core/config.service.ts
@@ -7,5 +7,5 @@ export type BaseUrls = Record<ServiceName, string>;
 /**
  * Defaults go through the dev-server proxy (proxy.conf.json), which forwards to the services'
- * http ports 5101 to 5106 — the same ports for `dotnet run --launch-profile http` and docker compose.
+ * http ports 5101 to 5107 — the same ports for `dotnet run --launch-profile http` and docker compose.
  */
 export const DEFAULT_BASE_URLS: BaseUrls = {
@@ -16,4 +16,5 @@ export const DEFAULT_BASE_URLS: BaseUrls = {
   sales: '/svc/sales',
   payment: '/svc/payment',
+  loadtest: '/svc/loadtest',
 };
 
```

Modify `src/Frontend/src/app/core/models.ts`:

```diff
--- a/src/Frontend/src/app/core/models.ts
+++ b/src/Frontend/src/app/core/models.ts
@@ -1,5 +1,5 @@
 // Shapes of the SupaDupa APIs. Enums are serialized as strings (JsonStringEnumConverter).
 
-export type ServiceName = 'identity' | 'manufacturer' | 'agency' | 'sync' | 'sales' | 'payment';
+export type ServiceName = 'identity' | 'manufacturer' | 'agency' | 'sync' | 'sales' | 'payment' | 'loadtest';
 
 export type AccountRole = 'Manufacturer' | 'Agency' | 'Admin';
@@ -213,4 +213,50 @@ export interface SyncStatusDto {
 }
 
+// ---- Load tests ----
+export type LoadTestModeState = 'Off' | 'Changing' | 'On' | 'Incomplete';
+export type LoadTestStatus = 'Preparing' | 'Running' | 'Completed' | 'Stopped' | 'Failed';
+
+/** null means no limit. */
+export interface HardwareLimitDto {
+  name: string;
+  cpus: number | null;
+  memoryMb: number | null;
+}
+
+export interface LoadTestModeDto {
+  state: LoadTestModeState;
+  problem: string | null;
+  maxCpus: number;
+  maxMemoryMb: number;
+  limits: HardwareLimitDto[];
+}
+
+export interface LoadTestDto {
+  id: number;
+  status: LoadTestStatus;
+  reason: string | null;
+  stopRequested: boolean;
+  targetRate: number;
+  durationMinutes: number;
+  limits: HardwareLimitDto[];
+  startedAt: string;
+  endedAt: string | null;
+  elapsedSeconds: number;
+  sent: number;
+  failed: number;
+  dropped: number;
+  reachedRate: number;
+  /** p95Ms and p99Ms are null when no request of this kind succeeded. */
+  responseTimes: { kind: string; p95Ms: number | null; p99Ms: number | null }[];
+  syncRan: 'Yes' | 'No' | 'Unknown';
+  isActive: boolean;
+}
+
+export interface LoadTestOverviewDto {
+  mode: LoadTestModeDto;
+  /** Newest first, the running one included. */
+  tests: LoadTestDto[];
+}
+
 // ---- Sales ----
 export type OrderStatus = 'Pending' | 'Completed' | 'Failed';
```

Modify `src/Frontend/src/app/core/api.service.ts`:

```diff
--- a/src/Frontend/src/app/core/api.service.ts
+++ b/src/Frontend/src/app/core/api.service.ts
@@ -13,5 +13,8 @@ import {
   ImportResultDto,
   ImportVehiclesRequest,
+  HardwareLimitDto,
   InventoryItemDto,
+  LoadTestDto,
+  LoadTestOverviewDto,
   LoginRequest,
   LoginResponse,
@@ -199,4 +202,26 @@ export class ApiService {
   }
 
+  // ---------- Admin: load tests ----------
+  /** Polled by the Lab page, so it stays out of the request log. */
+  getLoadTests() {
+    return this.send<LoadTestOverviewDto>('GET', 'loadtest', '/api/load-tests', undefined, undefined, new HttpContext().set(SKIP_REQUEST_LOG, true));
+  }
+
+  setLoadTestMode(enabled: boolean) {
+    return this.send<unknown>('PUT', 'loadtest', '/api/load-test-mode', { enabled });
+  }
+
+  setHardwareLimits(limits: HardwareLimitDto[]) {
+    return this.send<unknown>('PUT', 'loadtest', '/api/load-test-mode/limits', { limits });
+  }
+
+  startLoadTest(body: { targetRate: number; durationMinutes: number }) {
+    return this.send<LoadTestDto>('POST', 'loadtest', '/api/load-tests', body);
+  }
+
+  stopLoadTest(id: number) {
+    return this.send<LoadTestDto>('POST', 'loadtest', `/api/load-tests/${id}/stop`, {});
+  }
+
   // ---------- Sales & Payment ----------
   createOrder(body: { importedVehicleId: number; customerId: number; amount: number }) {
```

Modify `src/Frontend/src/app/pages/account/account.html`:

```diff
--- a/src/Frontend/src/app/pages/account/account.html
+++ b/src/Frontend/src/app/pages/account/account.html
@@ -84,4 +84,5 @@
     <label>Sales <input name="sales" [(ngModel)]="urls.sales" /></label>
     <label>Payment <input name="payment" [(ngModel)]="urls.payment" /></label>
+    <label>Load test <input name="loadtest" [(ngModel)]="urls.loadtest" /></label>
     <button type="submit">Save</button>
     <button type="button" class="btn-secondary" (click)="resetUrls()">Reset</button>
```

- [ ] **Step 2: Add the tab**

Create `src/Frontend/src/app/pages/lab/load-tests.ts`:

```typescript
import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { HardwareLimitDto, LoadTestOverviewDto } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';

const POLL_MS = 2000;

const SERVICE_LABELS: Record<string, string> = {
  identity: 'Identity',
  manufacturer: 'Manufacturer',
  'sql-manufacturer': 'Manufacturer database',
  agency: 'Agency',
  sync: 'Sync',
  sales: 'Sales',
  payment: 'Payment',
  'sql-agency': 'Agency database',
};

/** Load-test mode, hardware limits, the running load test and the latest results. */
@Component({
  selector: 'app-load-tests',
  imports: [FormsModule, DatePipe, DecimalPipe, StatusComponent],
  templateUrl: './load-tests.html',
})
export class LoadTestsComponent {
  private readonly api = inject(ApiService);

  protected readonly overview = signal<LoadTestOverviewDto | null>(null);
  protected readonly loadAction = new Action();
  protected readonly modeAction = new Action();
  protected readonly limitsAction = new Action();
  protected readonly startAction = new Action();
  protected readonly stopAction = new Action();

  protected readonly mode = computed(() => this.overview()?.mode ?? null);
  // @BR-admin-load-test-017
  protected readonly running = computed(() => this.overview()?.tests.find((t) => t.isActive) ?? null);
  protected readonly results = computed(() => this.overview()?.tests.filter((t) => !t.isActive) ?? []);
  protected readonly canEditLimits = computed(() => {
    const state = this.mode()?.state;
    return (state === 'On' || state === 'Incomplete') && !this.running();
  });

  /** The limits being edited, or null while the table just shows the current ones. */
  protected readonly draft = signal<HardwareLimitDto[] | null>(null);
  protected readonly openResult = signal<number | null>(null);
  protected form = { targetRate: 50, durationMinutes: 5 };

  constructor() {
    void this.load();
    const timer = setInterval(() => {
      if (!document.hidden) void this.load();
    }, POLL_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  async load(): Promise<void> {
    const overview = await this.loadAction.run(() => this.api.getLoadTests());
    if (overview) this.overview.set(overview);
  }

  async setMode(enabled: boolean): Promise<void> {
    this.draft.set(null);
    await this.modeAction.run(() => this.api.setLoadTestMode(enabled));
    await this.load();
  }

  editLimits(): void {
    this.draft.set((this.mode()?.limits ?? []).map((limit) => ({ ...limit })));
  }

  async saveLimits(): Promise<void> {
    const current = this.mode()?.limits ?? [];
    const changed = (this.draft() ?? []).filter((limit) => {
      const before = current.find((c) => c.name === limit.name);
      return before?.cpus !== limit.cpus || before?.memoryMb !== limit.memoryMb;
    });
    if (changed.length > 0) {
      await this.limitsAction.run(() => this.api.setHardwareLimits(changed));
      if (this.limitsAction.error()) return;
    }
    this.draft.set(null);
    await this.load();
  }

  async start(): Promise<void> {
    await this.startAction.run(() => this.api.startLoadTest(this.form));
    await this.load();
  }

  async stop(id: number): Promise<void> {
    await this.stopAction.run(() => this.api.stopLoadTest(id));
    await this.load();
  }

  toggleResult(id: number): void {
    this.openResult.set(this.openResult() === id ? null : id);
  }

  protected label(name: string): string {
    return SERVICE_LABELS[name] ?? name;
  }

  protected duration(seconds: number): string {
    const minutes = Math.floor(seconds / 60);
    return `${minutes}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
  }
}
```

Create `src/Frontend/src/app/pages/lab/load-tests.html`:

```html
@if (mode(); as m) {
  <section class="card">
    <div class="card-head">
      <h2>Load-test mode</h2>
      <span class="badge" [attr.data-status]="m.state === 'On' ? 'Succeeded' : m.state === 'Incomplete' ? 'Failed' : 'Stopped'">{{ m.state }}</span>
    </div>
    <p class="muted">While it is on, the APIs accept any number of requests and run within the limits below. Switching restarts the APIs, which takes a minute or two.</p>
    @if (m.problem) { <div class="alert alert-error" role="alert">{{ m.problem }}</div> }
    @if (m.state === 'Changing') { <p role="status">Restarting. This page updates by itself.</p> }
    <p class="button-row">
      <button type="button" (click)="setMode(true)" [disabled]="m.state === 'On' || m.state === 'Changing' || !!running() || modeAction.busy()">Turn on</button>
      <button type="button" class="btn-secondary" (click)="setMode(false)" [disabled]="m.state === 'Off' || m.state === 'Changing' || !!running() || modeAction.busy()">Turn off</button>
    </p>
    <app-status [action]="modeAction" />

    <form (ngSubmit)="saveLimits()">
      <div class="table-wrap">
        <table>
          <caption>Hardware limits. Docker has {{ m.maxCpus }} CPUs and {{ m.maxMemoryMb | number }} MB.</caption>
          <thead><tr><th>Service</th><th class="num">CPUs</th><th class="num">Memory (MB)</th></tr></thead>
          <tbody>
            @if (draft(); as limits) {
              @for (l of limits; track l.name) {
                <tr>
                  <td>{{ label(l.name) }}</td>
                  <td class="num"><input type="number" step="0.1" min="0.1" [max]="m.maxCpus" [name]="l.name + '-cpus'" [(ngModel)]="l.cpus" [attr.aria-label]="label(l.name) + ' CPUs'" required /></td>
                  <td class="num"><input type="number" [min]="l.name.startsWith('sql-') ? 2048 : 6" [max]="m.maxMemoryMb" [name]="l.name + '-memory'" [(ngModel)]="l.memoryMb" [attr.aria-label]="label(l.name) + ' memory in MB'" required /></td>
                </tr>
              }
            } @else {
              @for (l of m.limits; track l.name) {
                <tr>
                  <td>{{ label(l.name) }}</td>
                  <td class="num">{{ l.cpus ?? 'No limit' }}</td>
                  <td class="num">{{ l.memoryMb === null ? 'No limit' : (l.memoryMb | number) }}</td>
                </tr>
              }
            }
          </tbody>
        </table>
      </div>
      <p class="button-row">
        @if (draft()) {
          <button type="submit" [disabled]="!canEditLimits() || limitsAction.busy()">Apply and restart</button>
          <button type="button" class="btn-secondary" (click)="draft.set(null)">Cancel</button>
        } @else {
          <button type="button" class="btn-secondary" (click)="editLimits()" [disabled]="!canEditLimits()">Change limits</button>
        }
      </p>
    </form>
    <app-status [action]="limitsAction" />
  </section>

  <section class="card">
    @if (running(); as t) {
      <div class="card-head">
        <h2>Load test #{{ t.id }}</h2>
        <span class="badge" data-status="Running">{{ t.stopRequested ? 'Stopping' : t.status }}</span>
      </div>
      @if (t.status === 'Preparing') { <p class="muted">Creating test accounts. The numbers start after that.</p> }
      <dl class="facts">
        <dt>Time</dt><dd>{{ duration(t.elapsedSeconds) }} of {{ t.durationMinutes }}:00</dd>
        <dt>Target rate</dt><dd>{{ t.targetRate | number }} requests/s</dd>
        <dt>Reached rate</dt><dd>{{ t.reachedRate | number: '1.0-0' }} requests/s</dd>
        <dt>Sent</dt><dd>{{ t.sent | number }}</dd>
        <dt>Failed</dt><dd>{{ t.failed | number }} <span class="muted small">got an error or no answer</span></dd>
        <dt>Dropped</dt><dd>about {{ t.dropped | number }} <span class="muted small">never sent, because earlier requests were still waiting</span></dd>
      </dl>
      <p class="button-row"><button type="button" class="btn-danger" (click)="stop(t.id)" [disabled]="t.stopRequested || stopAction.busy()">Stop</button></p>
      <app-status [action]="stopAction" />
    } @else {
      <h2>Run a load test</h2>
      <p class="muted">Sends about 80% reads and 20% writes to Identity, Manufacturer and Agency. The accounts, vehicles and sales it creates stay in the databases.</p>
      <form class="inline-form" (ngSubmit)="start()">
        <label>Requests per second (1 to 1,000) <input name="targetRate" type="number" min="1" max="1000" [(ngModel)]="form.targetRate" required /></label>
        <label>Minutes (1 to 60) <input name="durationMinutes" type="number" min="1" max="60" [(ngModel)]="form.durationMinutes" required /></label>
        <button type="submit" [disabled]="m.state !== 'On' || startAction.busy()">Start</button>
      </form>
      @if (m.state !== 'On') { <p class="muted">Turn load-test mode on first.</p> }
      <app-status [action]="startAction" />
    }
  </section>

  <section class="card">
    <h2>Results</h2>
    @if (results().length === 0) {
      <p class="muted">No load test has finished yet.</p>
    } @else {
      <div class="table-wrap">
        <table>
          <caption>Latest 10</caption>
          <thead><tr><th>Test</th><th>Started</th><th>Status</th><th class="num">Time</th><th class="num">Target/s</th><th class="num">Reached/s</th><th class="num">Sent</th><th class="num">Failed</th><th class="num">Dropped (about)</th><th></th></tr></thead>
          <tbody>
            @for (t of results(); track t.id) {
              <tr>
                <td>#{{ t.id }}</td>
                <td>{{ t.startedAt | date: 'short' }}</td>
                <td><span class="badge" [attr.data-status]="t.status">{{ t.status }}</span></td>
                <td class="num">{{ duration(t.elapsedSeconds) }}</td>
                <td class="num">{{ t.targetRate | number }}</td>
                <td class="num">{{ t.reachedRate | number: '1.0-0' }}</td>
                <td class="num">{{ t.sent | number }}</td>
                <td class="num">{{ t.failed | number }}</td>
                <td class="num">{{ t.dropped | number }}</td>
                <td><button type="button" class="btn-small btn-secondary" (click)="toggleResult(t.id)" [attr.aria-expanded]="openResult() === t.id">{{ openResult() === t.id ? 'Hide' : 'Details' }}</button></td>
              </tr>
              @if (openResult() === t.id) {
                <tr>
                  <td colspan="10">
                    @if (t.reason) { <p><strong>Why it failed:</strong> {{ t.reason }}</p> }
                    <p>Vehicle sync during the test: {{ t.syncRan === 'Unknown' ? 'unknown, Sync did not answer or could not tell' : t.syncRan }}</p>
                    <div class="grid-2">
                      <table>
                        <caption>Response times of successful requests</caption>
                        <thead><tr><th>Request</th><th class="num">p95</th><th class="num">p99</th></tr></thead>
                        <tbody>
                          @for (r of t.responseTimes; track r.kind) {
                            <tr>
                              <td>{{ r.kind }}</td>
                              @if (r.p95Ms === null) { <td class="num" colspan="2">No results</td> } @else { <td class="num">{{ r.p95Ms | number: '1.0-0' }} ms</td><td class="num">{{ r.p99Ms | number: '1.0-0' }} ms</td> }
                            </tr>
                          } @empty {
                            <tr><td colspan="3">No results</td></tr>
                          }
                        </tbody>
                      </table>
                      <table>
                        <caption>Hardware limits it ran with</caption>
                        <thead><tr><th>Service</th><th class="num">CPUs</th><th class="num">Memory (MB)</th></tr></thead>
                        <tbody>
                          @for (l of t.limits; track l.name) {
                            <tr><td>{{ label(l.name) }}</td><td class="num">{{ l.cpus ?? 'No limit' }}</td><td class="num">{{ l.memoryMb === null ? 'No limit' : (l.memoryMb | number) }}</td></tr>
                          }
                        </tbody>
                      </table>
                    </div>
                  </td>
                </tr>
              }
            }
          </tbody>
        </table>
      </div>
    }
  </section>
}
<app-status [action]="loadAction" />
```

Modify `src/Frontend/src/app/pages/lab/lab.ts`:

```diff
--- a/src/Frontend/src/app/pages/lab/lab.ts
+++ b/src/Frontend/src/app/pages/lab/lab.ts
@@ -8,4 +8,5 @@ import { Action } from '../../shared/action';
 import { RoleGuardComponent } from '../../shared/role-guard';
 import { StatusComponent } from '../../shared/status';
+import { LoadTestsComponent } from './load-tests';
 
 const POLL_MS = 3000;
@@ -14,5 +15,5 @@ const POLL_MS = 3000;
 @Component({
   selector: 'app-lab-page',
-  imports: [FormsModule, DatePipe, CurrencyPipe, StatusComponent, RoleGuardComponent],
+  imports: [FormsModule, DatePipe, CurrencyPipe, StatusComponent, RoleGuardComponent, LoadTestsComponent],
   templateUrl: './lab.html',
 })
@@ -21,5 +22,5 @@ export class LabPage {
   private readonly session = inject(SessionService);
 
-  protected readonly tab = signal<'admin' | 'sales'>('admin');
+  protected readonly tab = signal<'admin' | 'load' | 'sales'>('admin');
 
   // Sync
@@ -62,5 +63,5 @@ export class LabPage {
       untracked(() => {
         if (role === 'Admin') {
-          this.tab.set('admin');
+          if (this.tab() === 'sales') this.tab.set('admin');
           void this.loadSync();
           void this.loadPaymentMode();
```

Modify `src/Frontend/src/app/pages/lab/lab.html`:

```diff
--- a/src/Frontend/src/app/pages/lab/lab.html
+++ b/src/Frontend/src/app/pages/lab/lab.html
@@ -2,4 +2,5 @@
 <p class="tabs">
   <button type="button" class="btn-small" [class.btn-secondary]="tab() !== 'admin'" (click)="tab.set('admin')">Admin controls</button>
+  <button type="button" class="btn-small" [class.btn-secondary]="tab() !== 'load'" (click)="tab.set('load')">Load tests</button>
   <button type="button" class="btn-small" [class.btn-secondary]="tab() !== 'sales'" (click)="tab.set('sales')">Sale across services</button>
 </p>
@@ -78,4 +79,8 @@
     </div>
   </app-role-guard>
+} @else if (tab() === 'load') {
+  <app-role-guard role="Admin">
+    <app-load-tests />
+  </app-role-guard>
 } @else {
   <app-role-guard role="Agency">
```

- [ ] **Step 3: Build**

```bash
(cd src/Frontend && npm run build)
```

Expected: `Application bundle generation complete`, no errors.

- [ ] **Step 4: Real check in the browser**

Restart the dev server (`npm start` in `src/Frontend`), because `proxy.conf.json` changed. Log in as the admin and open **Lab → Load tests**.

1. Mode off: Start and Change limits can't be used, and the page says to turn the mode on first.
2. Turn on: the badge shows Changing, then On, without a reload.
3. Change limits: 1,000 MB for a database server is refused, with the allowed range in the message. Agency at 2 CPUs is applied.
4. Start 20 requests per second for 1 minute: time, target rate, reached rate, sent, failed and dropped keep changing. Leave the page and come back: the test is still there.
5. Start another test and stop it: the status becomes Stopped.
6. Details: response times, limits (Agency 2 CPUs) and the sync answer.
7. Narrow window (375 px) and dark mode: the tables scroll sideways and everything is readable.
8. Log in as an agency: the tab says it needs the admin.

Turn the mode off again.

- [ ] **Step 5: Commit**

```bash
git add src/Frontend/proxy.conf.json src/Frontend/src
git commit -m "Add the Load tests tab to the Lab page" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
```

---

### Task 7: Retire the terminal script and update the docs

**Files:**
- Delete: `tests/LoadTests/run-stress.ps1`
- Modify: `tests/LoadTests/README.md`, `tests/LoadTests/stress.js`, `docs/technical/known-problems.md`, `README.md`

**Interfaces:**
- Consumes: the finished feature.
- Produces: nothing that other code uses.

**Owns:** `@BR-admin-load-test-028`

- [ ] **Step 1: See the check fail**

```bash
git grep -n "run-stress" -- ':!docs/agentic-workflow'
```

Expected: several lines, in `run-stress.ps1`, `README.md` and `stress.js`.

- [ ] **Step 2: Delete the script and change the docs**

```bash
git rm tests/LoadTests/run-stress.ps1
```

Modify `tests/LoadTests/README.md`:

````diff
--- a/tests/LoadTests/README.md
+++ b/tests/LoadTests/README.md
@@ -1,3 +1,3 @@
-# Stress tests (k6)
+# Load tests (k6)
 
 [k6](https://k6.io) runs on your machine with no limits. The three APIs run in Docker with capped CPU and memory, so the test measures how they behave on small hardware.
@@ -6,10 +6,10 @@
 |---|---|
 | [`stress.js`](stress.js) | The k6 stress script: logs in once, then sends a mix of reads and writes to all three APIs. |
-| [`run-stress.ps1`](run-stress.ps1) | Asks for a number of requests per second and keeps that rate until you press Esc. |
+| [`load-test.js`](load-test.js) | `stress.js` at a fixed rate, for the Lab page. |
 | `docker-compose.loadtest.yml` in [`docker/manufacturer`](../../docker/manufacturer/docker-compose.loadtest.yml) and [`docker/agency`](../../docker/agency/docker-compose.loadtest.yml) | Compose overrides that limit each API's CPU and memory and turn off rate limiting. |
 
 ## Prerequisites
 
-- **k6:** `winget install GrafanaLabs.k6`. Open a new terminal afterwards so `k6` is on the PATH.
+- **k6**, only for the ramp below: `winget install GrafanaLabs.k6`. Open a new terminal afterwards so `k6` is on the PATH.
 - **SQL Server** running, with the Liquibase changelogs applied (see [`src/Database/README.md`](../../src/Database/README.md)).
 - **Docker Desktop** for the APIs.
@@ -46,52 +46,27 @@ k6 run -e PEAK_VUS=4 -e STAGE=5s -e AGENCIES=2 tests/LoadTests/stress.js
 `tests/LoadTests/results/` is git-ignored.
 
-### Fixed rate until you press Esc
+### Fixed rate
 
-`run-stress.ps1` asks for the number of **requests per second**, then sends that rate until you press **Esc** or
-**Ctrl+C**. k6 runs in the background. While it runs, a single status line updates in place:
+<!-- @BR-admin-load-test-028 -->
+Run fixed-rate load tests from the test UI: log in as the admin and open **Lab → Load tests**. The page turns load-test
+mode on, sets the hardware limits, and starts, follows and stops the test. The LoadTest service
+([`src/Services/LoadTest`](../../src/Services/LoadTest)) runs k6 for it, so k6 doesn't have to be installed.
+Start its stack once:
 
 ```powershell
-.\tests\LoadTests\run-stress.ps1
+docker pull grafana/k6:2.4.0
+docker compose -f docker/loadtest/docker-compose.yml up --build -d
 ```
 
-```text
-Requests per second: 150
-Target: 150 requests/s. Press Esc or Ctrl+C to stop.
-
-Elapsed 00:03:12 | Requests 28,744 | 149/s | Failed 0 | Dropped 0
-```
-
-The status line shows:
-
-- **Requests:** total sent so far.
-- **/s:** the actual rate over the last 5 seconds.
-- **Failed:** responses that were errors.
-- **Dropped:** requests k6 could not start on time, because all `MAX_VUS` virtual users (1,000 at most by default)
-  were still waiting for responses. This means the API can't keep up with the rate.
-
-Start low (50, 100, 200…). A rate far above the API's capacity, such as 50,000/s, only produces dropped and refused
-requests.
-
-After you stop, k6 finishes the requests still in flight, then prints its summary: latency percentiles per
-endpoint, errors and the actual requests per second. k6's full output is saved to
-`tests/LoadTests/results/run-stress-<date>.log`.
-
-Skip the question with `-Rate`, stop by itself with `-StopAfter <seconds>`, and pass other script options with
-`-ExtraArgs`:
-
-```powershell
-.\tests\LoadTests\run-stress.ps1 -Rate 150 -StopAfter 600 -ExtraArgs @('-e', 'WRITE_RATIO=0.3')
-```
-
-This mode doesn't slow down when the API does: k6 starts requests on schedule whatever the response times. So it
+A fixed rate doesn't slow down when the API does: k6 starts requests on schedule whatever the response times. So it
 is the way to find the API's limit:
 
-- **Below the limit:** latency stays flat and the summary's `http_reqs` per second matches your rate.
-- **At the limit:** p95/p99 latency climbs while you watch, and k6 reports `dropped_iterations`. Those are
-  requests it could not start because every virtual user was still waiting on a slow response.
+- **Below the limit:** response times stay flat and the reached rate matches the target rate.
+- **At the limit:** p95 and p99 climb, and requests are **dropped**: k6 could not start them because too many earlier
+  ones were still waiting for an answer.
+- **Failed** requests were sent, but got an error or no answer.
 
 Try increasing rates (50, 100, 150…). The highest one that still meets your latency target is the capacity at the
-current limits. Under the hood it is `k6 run -e RATE=<n> tests/LoadTests/stress.js`, which also works on its own and
-stops after `DURATION` (24h by default).
+current limits.
 
 ## API limits
@@ -141,6 +116,5 @@ Pass options with `-e NAME=value`, e.g. `k6 run -e PEAK_VUS=400 -e STAGE=3m test
 | `AGENCIES` | `4` | Agency accounts. Each virtual user sticks to one, spreading load over both Agency shards. |
 | `THINK_MS` | `300` (`0` with `RATE`) | Maximum random pause per iteration, in milliseconds |
-| `RATE` | off | Constant-rate mode instead of the ramp: target HTTP requests per second |
-| `DURATION` | `24h` | How long constant-rate mode runs |
+| `RATE`, `DURATION` | off | Fixed rate instead of the ramp. Set by the LoadTest service. |
 | `MAX_VUS` | `2 × RATE`, between 100 and 1000 | Requests in flight in constant-rate mode. Past it, k6 counts dropped requests instead of opening more connections. Raise it only if requests are dropped while latency is still low. |
 | `IDENTITY_URL` | `http://localhost:5101` | |
````

Modify `tests/LoadTests/stress.js`:

```diff
--- a/tests/LoadTests/stress.js
+++ b/tests/LoadTests/stress.js
@@ -24,5 +24,5 @@
 //   THINK_MS      max random pause per iteration, in ms            (default 300, 0 with RATE)
 //   RATE          constant-rate mode instead of the ramp: target HTTP requests per second
-//   DURATION      how long constant-rate mode runs                  (default 24h; run-stress.ps1 stops it on Esc)
+//   DURATION      how long constant-rate mode runs                  (default 24h; the LoadTest service sets it)
 //   MAX_VUS       requests in flight in constant-rate mode          (default 2 x RATE, between 100 and 1000)
 //   IDENTITY_URL / MANUFACTURER_URL / AGENCY_URL                   (default http://localhost:5101 / 5102 / 5103)
@@ -51,5 +51,5 @@ const STAGE = __ENV.STAGE || '2m';
 const WRITE_RATIO = parseFloat(__ENV.WRITE_RATIO || '0.2');
 const AGENCY_COUNT = parseInt(__ENV.AGENCIES || '4', 10);
-// Constant-rate mode: RATE = target HTTP requests per second, kept up for DURATION (run-stress.ps1 uses it).
+// Constant-rate mode: RATE = target HTTP requests per second, kept up for DURATION (load-test.js uses it).
 const RATE = parseFloat(__ENV.RATE || '0');
 const DURATION = __ENV.DURATION || '24h';
```

Modify `docs/technical/known-problems.md`:

```diff
--- a/docs/technical/known-problems.md
+++ b/docs/technical/known-problems.md
@@ -47,2 +47,3 @@ To stop a service, name its stack: `docker compose -f docker/agency/docker-compo
 |---|---------|
 | 18 | Every service holds the key that signs logins, so any one of them can create a token for any role. Sync uses this to call Manufacturer without a user. |
+| 20 | LoadTest controls Docker to restart the other stacks, so whoever takes over that one service controls every container, and through them this computer. |
```

Modify `README.md`:

````diff
--- a/README.md
+++ b/README.md
@@ -16,4 +16,5 @@ Built for portability and quick setup; some features are intentionally deferred
 | **Sales** (`src/Services/Sales`) | Orders: a sale that reserves the vehicle in Agency, charges it in Payment, then marks it sold in Agency. | One database |
 | **Payment** (`src/Services/Payment`) | A fake payment provider that can approve, decline, answer slowly or hang. | One database |
+| **LoadTest** (`src/Services/LoadTest`) | Runs load tests for the Lab page: switches load-test mode, sets hardware limits, starts k6 and keeps the latest 10 results. | None (files) |
 
 Identity and Manufacturer use one SQL Server instance (`sql-manufacturer`), the other four services another (`sql-agency`),
@@ -119,5 +120,5 @@ by a global query filter.
 | `Admin` (`Username`, `Password`) | Identity | The admin login. Leave out for no admin. |
 | `Sync` (`Interval`, `BatchSize`, `Enabled`) | Sync | Pause between scheduled syncs (`00:05:00`), vehicles per call, and whether the schedule is on at startup. |
-| `Services:{Name}:BaseUrl`, `TimeoutSeconds` | Sync, Sales | Addresses of the services they call. |
+| `Services:{Name}:BaseUrl`, `TimeoutSeconds` | Sync, Sales, LoadTest | Addresses of the services they call. |
 | `Services:Manufacturer:BaseUrl` | Agency | URL of the Manufacturer service (`https://localhost:7102` in development). |
 | `Jwt` (`SecretKey`, `Issuer`, `Audience`, `ExpirationMinutes`) | all | Must be identical in every service. Identity signs tokens, the others validate them. |
@@ -149,5 +150,5 @@ Swagger UI is available at `/swagger` in Development. Each API project has a `.h
 ### 2b. Run with Docker Compose
 
-There are two stacks, each with its own SQL Server instance, that start and stop on their own. No .NET SDK or dev certificate
+There are two stacks, each with its own SQL Server instance, that start and stop on their own, and a small third one for load tests. No .NET SDK or dev certificate
 is needed.
 
@@ -156,4 +157,5 @@ is needed.
 | [docker/manufacturer](docker/manufacturer/docker-compose.yml) | Identity, Manufacturer | `localhost,1434` |
 | [docker/agency](docker/agency/docker-compose.yml) | Agency, Sync, Sales, Payment | `localhost,1435` |
+| [docker/loadtest](docker/loadtest/docker-compose.yml) (optional) | LoadTest | None |
 
 The first time, start the databases and create the schema with Liquibase (see [src/Database/README.md](src/Database/README.md)).
@@ -173,4 +175,5 @@ docker compose -f docker/agency/docker-compose.yml up --build -d
 | Sales | http://localhost:5105/swagger |
 | Payment | http://localhost:5106/swagger |
+| LoadTest | http://127.0.0.1:5107/swagger |
 
 The services use plain HTTP. Agency and Sync call Manufacturer through its published port (`http://host.docker.internal:5102`), as if
@@ -201,5 +204,5 @@ npm start   # http://localhost:4200
 ```
 
-The dev server proxies to the services' HTTP ports (5101 to 5106). **Account → Seed demo data** creates a manufacturer
+The dev server proxies to the services' HTTP ports (5101 to 5107). **Account → Seed demo data** creates a manufacturer
 and an agency with sample data. The header switches between logged-in accounts, and a side panel logs every request and
 response. See [src/Frontend/README.md](src/Frontend/README.md).
@@ -259,9 +262,8 @@ dotnet test SupaDupaDotNetBase.slnx
 - `tests/Shared.Tests` – hash ring and messaging pipeline unit tests.
 - `tests/Manufacturer.Application.Tests` – handler unit tests.
-- `tests/IntegrationTests` – runs all six services in memory (`WebApplicationFactory`) on SQLite in-memory databases
+- `tests/IntegrationTests` – runs all seven services in memory (`WebApplicationFactory`) on SQLite in-memory databases
   (two Agency shards, schema created from the EF model) and tests the full flows: auth, stock, buy requests, imports through real HTTP between services,
   sales, shard placement/isolation, and the Agency service working while the Manufacturer service is down.
-- `tests/LoadTests` – k6 stress test against the Docker stack, with CPU/memory-limited APIs from
-  `docker-compose.loadtest.yml` in each stack's folder. See [tests/LoadTests/README.md](tests/LoadTests/README.md).
+- `tests/LoadTests` – k6 scripts for load tests against the Docker stacks, run from the test UI (**Lab → Load tests**). See [tests/LoadTests/README.md](tests/LoadTests/README.md).
 
 ---
@@ -286,9 +288,12 @@ dotnet test SupaDupaDotNetBase.slnx
 | Manufacturer | `POST api/mock-data/vehicles` | Admin |
 | Manufacturer | `GET api/vehicle-feed` (called by Sync) | Admin, or a service token |
-| Sync | `GET api/sync`, `POST api/sync/run`, `POST api/sync/start`, `POST api/sync/stop` | Admin |
+| Sync | `GET api/sync` (also called by LoadTest) | Admin, or a service token |
+| Sync | `POST api/sync/run`, `POST api/sync/start`, `POST api/sync/stop` | Admin |
 | Sync | `GET api/vehicles` | any account |
 | Sales | `GET/POST api/orders` | Agency |
 | Payment | `GET/POST api/payments` | Agency |
 | Payment | `GET/PUT api/payment-mode` | Admin |
+| LoadTest | `GET/POST api/load-tests`, `POST api/load-tests/{id}/stop` | Admin |
+| LoadTest | `PUT api/load-test-mode`, `PUT api/load-test-mode/limits` | Admin |
 
 ---
@@ -334,5 +339,5 @@ SupaDupaBase/
 │   │   ├── Manufacturer/  Manufacturer.Api | .Application | .Domain | .Infrastructure
 │   │   ├── Agency/        Agency.Api | .Application | .Domain | .Infrastructure
-│   │   └── Sync/, Sales/, Payment/    One project each: Sync.Api, Sales.Api, Payment.Api
+│   │   └── Sync/, Sales/, Payment/, LoadTest/    One project each, e.g. Sync.Api
 │   ├── Database/          # Liquibase changelogs + one settings file per database
 │   ├── Frontend/          # Angular test UI for the APIs
@@ -342,9 +347,10 @@ SupaDupaBase/
 │   ├── Manufacturer.Application.Tests/
 │   ├── IntegrationTests/
-│   └── LoadTests/                 # k6 stress test
-├── docker/                        # Two separate stacks. Each folder has docker-compose.yml, docker-compose.loadtest.yml
+│   └── LoadTests/                 # k6 scripts
+├── docker/                        # Separate stacks. The first two folders have docker-compose.yml, docker-compose.loadtest.yml
 │   │                              # (CPU/memory limits, rate limiting off) and docker-compose.dcproj (Visual Studio, F5)
 │   ├── manufacturer/              # Identity, Manufacturer and their SQL Server
-│   └── agency/                    # Agency, Sync, Sales, Payment and their SQL Server
+│   ├── agency/                    # Agency, Sync, Sales, Payment and their SQL Server
+│   └── loadtest/                  # LoadTest, which controls the other two
 ├── Directory.Build.props          # Shared project settings (net10.0, nullable, implicit usings)
 └── SupaDupaDotNetBase.slnx
````

- [ ] **Step 3: See the check pass**

Run the command of step 1 again. Expected: no output.

- [ ] **Step 4: Run every test once more**

```bash
dotnet test tests/IntegrationTests && dotnet test tests/Shared.Tests && dotnet test tests/Manufacturer.Application.Tests
```

Expected: PASS, 90 + 15 + 30 tests.

- [ ] **Step 5: Commit**

```bash
git add tests/LoadTests docs/technical/known-problems.md README.md
git commit -m "Replace the fixed-rate terminal script with the Lab page" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
```
