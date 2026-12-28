---
doc-id: 2026-12-28-admin-load-test
status: ready
---

# Technical Design: Load tests from the admin portal

| Field | Value |
|-------|-------|
| Date | 2026-12-28 |
| Spec | [`docs/agentic-workflow/specs/2026-12-28-admin-load-test.md`](../specs/2026-12-28-admin-load-test.md) |
| BDD | N/A (off in this repo) |
| Tracker | N/A |

## 1. Overview

### Problem

Turning load-test mode on restarts Identity, Manufacturer and Agency, so none of them can be the one that does it. Something outside both stacks has to control Docker, run the load generator, and remember the results.

### Goals

- One new service, **LoadTest**, does all of this. The Lab page talks to it like to any other service.
- The existing stack files and `stress.js` stay the single source for limits and for the request mix.

### Non-Goals

- Everything in the spec's Out of Scope.
- Controlling the observability stack. LoadTest acts only on the `manufacturer` and `agency` stacks and its own load generator. It never starts, stops or changes monitoring.
- Resilience patterns. New problems go into `known-problems.md`, like before.

## 2. Context & High-Level Architecture

### Current state

- Load-test mode already exists as an override file per stack: `docker/{manufacturer,agency}/docker-compose.loadtest.yml`. Limits are variables (`AGENCY_CPUS`, `SQL_MEMORY`, ...), with defaults in the file or in a `.env` next to it.
- `tests/LoadTests/stress.js` already has a fixed-rate mode (`RATE`, `DURATION`). `run-stress.ps1` wraps it with live numbers and a clean stop, using k6's own HTTP API.
- `SyncController` already returns the latest 10 syncs, but only to an admin.

### High-level architecture

```mermaid
flowchart LR
  Page[Lab page] -->|admin login| LT[LoadTest API<br/>127.0.0.1:5107]
  LT -->|docker compose up| M[manufacturer stack<br/>Identity, Manufacturer, SQL]
  LT -->|docker compose up| A[agency stack<br/>Agency, Sync, Sales, Payment, SQL]
  LT -->|start, live numbers, stop| K[load generator<br/>k6 container, 1 CPU]
  K -->|requests| M
  K -->|requests| A
  LT -->|did a sync run?| A
  LT --- V[(results volume)]
```

LoadTest gets its own stack, `docker/loadtest`, started once with `docker compose up --build -d`. After that it comes back with Docker, like the other two.

### Checked before designing

Checked on 2026-12-28 with Docker 29.9.2, Compose 5.6.1 and the source code of k6 2.4.0. k6 itself has not been run yet. The compose checks were dry runs, which change nothing.

| Assumption | Result |
|---|---|
| Compose can manage the stacks from another folder | Yes. All 8 containers were recognised and none would restart |
| Database servers stay up when only API limits change | Yes. Only the APIs are recreated |
| The caller's own environment can leak into the stacks | **Yes.** `ASPNETCORE_ENVIRONMENT=Production` in the caller would have recreated both APIs. See ADR-admin-load-test-003 |
| k6 2.x still gives live numbers and a clean stop | Yes, but its HTTP API is now off unless `--address` is passed |
| One container can join both stack networks and get the scripts copied in, and a second one with the same name is refused | Yes, tried with a container that was never started, then removed |
| k6 says how a run ended | Yes, by exit code: 0 and 99 = ran to the end, 103 = stopped on request, anything else = failed |

## 3. Proposed Solution

### Architecture decisions

- `ADR-admin-load-test-001`: a separate LoadTest service, in its own container and stack
  - **Rationale**: it must survive the restart it causes, and a container starts with Docker, so no terminal is needed for each test.
  - **Accepted trade-off**: a third stack, and one terminal command the first time.
- `ADR-admin-load-test-002`: LoadTest controls Docker through the mounted Docker socket and the Docker CLI
  - **Rationale**: Compose is only available as a CLI, and the existing stack files can be reused unchanged.
  - **Accepted trade-off**: whoever takes over this container controls Docker, and so the computer. The limits on that are listed under Security. It goes into `known-problems.md`.
- `ADR-admin-load-test-003`: CLI calls get a clean environment that holds only `PATH`, `HOME` and the limit variables
  - **Rationale**: Compose lets the caller's environment win over `.env`, so LoadTest's own settings would otherwise change the stacks (checked above).
  - **Accepted trade-off**: settings given as `$env:NAME` in a terminal are unknown to LoadTest. Anything not default, such as a database password, must be in the stack's `.env`.
- `ADR-admin-load-test-004`: the load generator is its own container, started per test with `--cpus 1 --memory 1g` and the fixed name `supadupa-load-generator`
  - **Rationale**: Docker enforces the 1 CPU limit, the test survives a LoadTest restart, and Docker refuses a second container with the same name, so two tests can't run at once.
  - **Accepted trade-off**: 1 CPU may be too little near 1,000 requests per second. See Risks.
- `ADR-admin-load-test-005`: the load generator joins the Docker networks of both stacks and calls `http://identity:8080` and so on
  - **Rationale**: requests skip Docker Desktop's port forwarding, so the results are about the APIs.
  - **Accepted trade-off**: results aren't exactly comparable with earlier runs through ports 5101 to 5103.
- `ADR-admin-load-test-006`: whether load-test mode is on is read from the running containers, not stored
  - **Rationale**: it stays correct when someone runs `docker compose` by hand or the computer restarts.
  - **Accepted trade-off**: one extra Docker call (`docker inspect`) each time the page refreshes.
- `ADR-admin-load-test-007`: each load test is one JSON file in a Docker volume
  - **Rationale**: both database servers are part of what is being tested, and at most 10 small records are kept.
  - **Accepted trade-off**: unlike the other services, there is no database and no Liquibase changelog.
- `ADR-admin-load-test-008`: the load generator uses the unchanged `grafana/k6:2.4.0` image, and LoadTest copies the two scripts in before starting it (`docker create`, `docker cp`, `docker start`)
  - **Rationale**: no extra image to build and keep in step with the scripts.
  - **Accepted trade-off**: three Docker calls instead of one. If one fails, the container is removed and the test is *Failed*.

### Component Design

All in `src/Services/LoadTest/LoadTest.Api`, one project like Sync, Sales and Payment.

| Component | File | Responsibility | Why here |
|---|---|---|---|
| `LoadTestsController`, `LoadTestModeController` | `Controllers/` | HTTP and the `Admin` role | Same as the other services |
| `LoadTestRunner` | `Services/LoadTestRunner.cs` | All rules: what may start, stop or change, and when. One lock covers starting a test and changing the mode | One place decides, so rules can't contradict each other |
| `LoadTestMonitor` | `Services/LoadTestMonitor.cs` | Every 2 s: read live numbers, notice the end, save the result | Doesn't depend on the page being open |
| `IStacks` / `ComposeStacks` | `Services/ComposeStacks.cs` | Current mode and limits; apply a mode with limits | Hides Compose. Tests use a fake |
| `ILoadGenerator` / `K6Container` | `Services/K6Container.cs` | Start, live numbers, stop, how it ended | Hides k6 and Docker. Tests use a fake |
| `DockerCli` | `Services/DockerCli.cs` | Runs `docker` with a list of arguments, never a shell string | The only code that touches Docker |
| `LoadTestStore` | `Services/LoadTestStore.cs` | Reads and writes the JSON files, keeps the latest 10 | |
| Load test script | `tests/LoadTests/load-test.js` | Small wrapper around `stress.js` that adds a JSON result | `stress.js` keeps its text summary for terminal use |

### How it behaves

**Changing the mode or limits** runs in the background, because it takes up to a few minutes:

1. Refuse if a load test is running or another change is in progress.
2. Check the limits: at least 2 GB for a database server, and no more than Docker has (now 8 CPUs and 7.6 GB).
3. Run `docker compose up -d --no-build --wait` for each stack. *On* includes the override file, *off* leaves it out. Turning it on passes no limits, so the defaults apply. Changing limits passes all of them.
4. Call all six APIs for up to 60 seconds. Any HTTP answer counts, including 401. If one never answers, the state is *Incomplete*, with its name, and no load test can start.

**Running a load test**

1. Refuse unless the mode is on, no test is running, and Identity, Manufacturer and Agency answer within 3 seconds.
2. Save the test together with the limits read from the running containers, then create and start the load generator.
3. *Preparing* while the test accounts are created, then *Running*.
4. When the container ends, its exit code decides: 0 or 99 is *Completed*, 103 is *Stopped*, and so is a load generator that had to be stopped by force because it ignored a stop request for 5 seconds. Anything else is *Failed* with the last lines of its log or "ran out of memory". A test without a container, for example after a restart, is also *Failed*. The last live numbers are kept. A load generator that is still there 4 minutes after its planned end is stopped by force, and the test is *Failed*.
5. Ask Sync whether a sync overlapped the test. The result says *Unknown* if Sync doesn't answer, or if its latest sync began before the test and never finished: that one may be busy or stuck (known problem 15).

**What the numbers mean**

| Number | Source |
|---|---|
| Sent, failed | k6's counts for the test itself. Requests that create the accounts are left out |
| Reached rate | Live: the last 5 seconds. Result: sent divided by the time it ran |
| Dropped | k6 counts dropped *iterations*, and one iteration averages 1.24 requests. The number is multiplied by that, so it is shown as "about" |
| Response times | p95 and p99 per kind of request, **successful requests only**. A refused connection fails in about 0 ms and would make a broken API look fast. No successful request → "No results" |

### API Contracts

Admin only, same `ApiResponse<T>` envelope as the other services. All new, so nothing existing breaks.

```
GET  /api/load-tests                 -> { mode, tests[] }     newest first, includes the running one
POST /api/load-tests                 { targetRate, durationMinutes }                -> 202
POST /api/load-tests/{id}/stop                                                      -> 202
PUT  /api/load-test-mode             { enabled }                                    -> 202
PUT  /api/load-test-mode/limits      { limits: [{ name, cpus, memoryMb }] }         -> 202

mode: { state: Off | Changing | On | Incomplete, problem?, maxCpus, maxMemoryMb, limits: [{ name, cpus?, memoryMb? }] }
test: { id, status: Preparing | Running | Completed | Stopped | Failed, reason?, startedAt, endedAt?,
        elapsedSeconds, targetRate, durationMinutes, reachedRate, sent, failed, dropped,
        syncRan: Yes | No | Unknown, limits[], responseTimes: [{ kind, p95Ms?, p99Ms? }] }
```

- One `GET` returns everything the page needs. **Rationale**: polling every 2 s is 30 requests a minute, well under the normal limit of 100.
- Invalid numbers → 400 with the allowed range. Refused because of the current state → 409 with the reason.
- `GET /api/sync` also accepts the `Service` role. Its other endpoints stay admin only. **Rationale**: LoadTest asks after the admin's login may have expired.

### Data Model / Database Changes

N/A: no database (ADR-admin-load-test-007).

### Data Flow

```mermaid
sequenceDiagram
  participant P as Lab page
  participant L as LoadTest API
  participant K as Load generator
  participant S as APIs under test
  P->>L: start (rate, minutes)
  L->>S: do all three answer?
  L->>K: create, copy scripts, start
  K->>S: create accounts, then a fixed rate
  loop every 2 s
    L->>K: live numbers
    P->>L: GET /api/load-tests
  end
  opt admin stops it
    P->>L: stop
    L->>K: stop request
  end
  K-->>L: exit code + JSON result
  L->>S: did a sync run?
  L->>L: save, keep the latest 10
```

### UI design

**Design link**: none yet. The screen below is inferred from the spec and follows the current Lab page.

**Design system & platform**: web, the existing styles and shared parts (`Action`, `app-status`, `app-role-guard`, `card`, `badge`).

A third tab on the Lab page, **Load tests**, with three cards:

- **Load-test mode**: whether it is on, a button to switch it, and a table with CPU and memory for the 8 APIs and database servers. The table can be edited only while the mode is on and no test runs. Shows progress, and which service failed.
- **Run a load test**: requests per second, minutes, Start. During a test it shows the live numbers and Stop. Failed and dropped are separate, each with a one-line explanation.
- **Results**: the latest 10. Opening one shows response times per kind of request, the limits it ran with, and whether a sync ran.

## 4. Alternatives Considered

- **Proposed**: a separate container that uses the Docker CLI. It reuses the existing files and needs no terminal per test.
- **Rejected: a program on Windows, outside Docker**. It avoids the Docker socket, but someone has to start it after every reboot, which is the terminal work this feature removes.
- **Rejected: put it in Identity or another existing API**. Turning the mode on would stop the process doing it halfway, and a public API would gain control over Docker.
- **Rejected: change limits live with `docker update`**. It avoids a restart, but .NET and SQL Server read their memory limit at startup, so the results would be about the old limit.
- **Rejected: run k6 inside the LoadTest container**. One image fewer, but a restart of LoadTest would kill the test, and the 1 CPU limit would also slow LoadTest itself.

## 5. Implementation Map

| | File | What changes | BR/ADR |
|---|---|---|---|
| Create | `src/Services/LoadTest/LoadTest.Api/` (`Program.cs`, `Controllers/`, `Services/`, `Dockerfile`, settings) | The service above | BR-admin-load-test-001 to BR-admin-load-test-020, BR-admin-load-test-022 to BR-admin-load-test-027; all ADRs |
| Create | `docker/loadtest/docker-compose.yml`, `docker-compose.dcproj` | The third stack: port `127.0.0.1:5107`, Docker socket, `docker/` mounted read-only, results volume | ADR-admin-load-test-001, ADR-admin-load-test-002 |
| Create | `tests/LoadTests/load-test.js` | The wrapper with the JSON result, copied into the LoadTest image together with `stress.js` | BR-admin-load-test-016, BR-admin-load-test-024, BR-admin-load-test-025 |
| Modify | `src/Services/Sync/Sync.Api/Controllers/SyncController.cs` | `GET` also for `Service` | BR-admin-load-test-026 |
| Create | `src/Frontend/src/app/pages/lab/load-tests.ts`, `load-tests.html` | The new tab, as its own component | BR-admin-load-test-017 |
| Modify | `src/Frontend/`: `proxy.conf.json`, `core/{config.service,models,api.service}.ts`, `pages/lab/lab.{ts,html}` | Address, types, calls, tab | |
| Create | `tests/IntegrationTests/LoadTestTests.cs` | Rules, with fakes for `IStacks` and `ILoadGenerator` | |
| Modify | `tests/IntegrationTests/Infrastructure/TestPlatform.cs`, `IntegrationTests.csproj`, `SupaDupaDotNetBase.slnx` | Register the service | |
| Delete | `tests/LoadTests/run-stress.ps1` | Replaced by the page | BR-admin-load-test-028 |
| Modify | `tests/LoadTests/README.md`, comments in `stress.js`, `README.md`, `docs/technical/known-problems.md` | Describe the new way, and the Docker access | BR-admin-load-test-028 |

The stack files and the scheduled sync are not changed, so the sync keeps its schedule (BR-admin-load-test-021).

**Rough build order**: load test script → LoadTest service with fakes and tests → real Docker and k6 parts → stack → page → retire the script and update the docs. The script comes first because it carries the most risk (see Risks).

## 6. Test Strategy

**Integration tests** (NUnit, `WebApplicationFactory`, fakes for the two interfaces) cover every refusal, both ends of each allowed range, two starts at the same moment, stop just after the end, each exit code, a restart with a test in progress, the 11th result, and Sync not answering.

**Automated**: `dotnet test tests/IntegrationTests`, `npm run build` in `src/Frontend`, `docker compose -f docker/loadtest/docker-compose.yml config -q`.

**Manual, on the real stacks**, because the fakes can't prove these:

- Mode on, limits changed, mode off: `docker inspect` shows the expected limits each time.
- A short test, a stopped test, a test with Agency stopped halfway, and a killed load generator.
- Numbers on the page compared with k6's own output for the same run.
- The highest rate one CPU of load generator can really send.

## 7. Risks & Mitigations

| Risk | Impact | Likelihood | Mitigation |
|---|---|---|---|
| One CPU or 1 GB isn't enough for the load generator at high rates, so it drops requests the APIs could have handled | High: wrong conclusions about hardware | Medium | Measure first. If it falls short, propose changing the 1 CPU rule in the spec or lowering the maximum rate |
| The Docker machine has 7.6 GB, and about 6 GB was in use | High: containers get killed | Medium | "Ran out of memory" is shown as the reason. Stop the other project's containers before large tests |
| A limit too small for an API to start | Low | Medium | The state becomes *Incomplete* with its name. Raise the limit or turn the mode off |
| A setting was given in a terminal and isn't in `.env` | Medium: a stack restarts with default settings | Low | Documented in the README and in the stack's comments |
| k6 changes its HTTP API or exit codes | Medium | Low | The version is pinned to 2.4.0 |

## 8. Cross-Cutting Concerns

### Security

- Port 5107 is published on `127.0.0.1` only, so other computers can't reach it. Other containers on this computer still can, but they need an admin login.
- Every endpoint needs the `Admin` role, and no other website is allowed to call it (no CORS origins).
- Stack names, service names and file paths are fixed in code. A request can only choose on or off, numbers within a range, and one of the 8 known names.
- Responses never include container environment variables, which hold passwords.
- The container runs as root, because the Docker socket requires it.

### Performance

LoadTest is idle except for one small read every 2 seconds. Live numbers are at most about 4 seconds old, under the required 5.

Logins last 480 minutes in load-test mode and a test at most 60, so no login expires during a test.

### Monitoring & Observability

The same logging setup as the other services. Every mode change, start, stop and end is logged. Nothing depends on Kibana.

### Backward Compatibility

The stacks still work from a terminal exactly as before. Only `run-stress.ps1` goes away.

### Migration & Rollout

Two images have to be downloaded once: `grafana/k6:2.4.0` and `docker:29-cli`, which provides the Docker CLI and Compose. The user approves this before it happens.

## 9. Open Questions

None blocking. One is answered while building:

- [ ] Is 1 CPU enough for the load generator at 1,000 requests per second? Measured in the first build step. Owner: whoever builds it; the user decides if a rule has to change.
