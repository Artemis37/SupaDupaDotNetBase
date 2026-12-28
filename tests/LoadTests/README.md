# Stress tests (k6)

[k6](https://k6.io) runs on your machine with no limits. The three APIs run in Docker with capped CPU and memory, so the test measures how they behave on small hardware.

| File | Purpose |
|---|---|
| [`stress.js`](stress.js) | The k6 stress script: logs in once, then sends a mix of reads and writes to all three APIs. |
| [`run-stress.ps1`](run-stress.ps1) | Asks for a number of requests per second and keeps that rate until you press Esc. |
| `docker-compose.loadtest.yml` in [`docker/manufacturer`](../../docker/manufacturer/docker-compose.loadtest.yml) and [`docker/agency`](../../docker/agency/docker-compose.loadtest.yml) | Compose overrides that limit each API's CPU and memory and turn off rate limiting. |

## Prerequisites

- **k6:** `winget install GrafanaLabs.k6`. Open a new terminal afterwards so `k6` is on the PATH.
- **SQL Server** running, with the Liquibase changelogs applied (see [`src/Database/README.md`](../../src/Database/README.md)).
- **Docker Desktop** for the APIs.

## Run

From the repo root:

```powershell
# 1. Start the APIs with limits and rate limiting off
docker compose -f docker/manufacturer/docker-compose.yml -f docker/manufacturer/docker-compose.loadtest.yml up -d
docker compose -f docker/agency/docker-compose.yml -f docker/agency/docker-compose.loadtest.yml up -d

# 2. Run the stress test (about 12 minutes by default)
k6 run tests/LoadTests/stress.js

# 3. Back to the normal stack (no limits, rate limiting on)
docker compose -f docker/manufacturer/docker-compose.yml up -d
docker compose -f docker/agency/docker-compose.yml up -d
```

To see a live dashboard at http://localhost:5665 and save an HTML report when the run ends:

```powershell
$env:K6_WEB_DASHBOARD="true"; $env:K6_WEB_DASHBOARD_EXPORT="tests/LoadTests/results/stress-report.html"; k6 run tests/LoadTests/stress.js
```

Before a long run, check that everything works with a 30-second smoke run:

```powershell
k6 run -e PEAK_VUS=4 -e STAGE=5s -e AGENCIES=2 tests/LoadTests/stress.js
```

`tests/LoadTests/results/` is git-ignored.

### Fixed rate until you press Esc

`run-stress.ps1` asks for the number of **requests per second**, then sends that rate until you press **Esc** or
**Ctrl+C**. k6 runs in the background. While it runs, a single status line updates in place:

```powershell
.\tests\LoadTests\run-stress.ps1
```

```text
Requests per second: 150
Target: 150 requests/s. Press Esc or Ctrl+C to stop.

Elapsed 00:03:12 | Requests 28,744 | 149/s | Failed 0 | Dropped 0
```

The status line shows:

- **Requests:** total sent so far.
- **/s:** the actual rate over the last 5 seconds.
- **Failed:** responses that were errors.
- **Dropped:** requests k6 could not start on time, because all `MAX_VUS` virtual users (1,000 at most by default)
  were still waiting for responses. This means the API can't keep up with the rate.

Start low (50, 100, 200…). A rate far above the API's capacity, such as 50,000/s, only produces dropped and refused
requests.

After you stop, k6 finishes the requests still in flight, then prints its summary: latency percentiles per
endpoint, errors and the actual requests per second. k6's full output is saved to
`tests/LoadTests/results/run-stress-<date>.log`.

Skip the question with `-Rate`, stop by itself with `-StopAfter <seconds>`, and pass other script options with
`-ExtraArgs`:

```powershell
.\tests\LoadTests\run-stress.ps1 -Rate 150 -StopAfter 600 -ExtraArgs @('-e', 'WRITE_RATIO=0.3')
```

This mode doesn't slow down when the API does: k6 starts requests on schedule whatever the response times. So it
is the way to find the API's limit:

- **Below the limit:** latency stays flat and the summary's `http_reqs` per second matches your rate.
- **At the limit:** p95/p99 latency climbs while you watch, and k6 reports `dropped_iterations`. Those are
  requests it could not start because every virtual user was still waiting on a slow response.

Try increasing rates (50, 100, 150…). The highest one that still meets your latency target is the capacity at the
current limits. Under the hood it is `k6 run -e RATE=<n> tests/LoadTests/stress.js`, which also works on its own and
stops after `DURATION` (24h by default).

## API limits

The defaults come from the `docker-compose.loadtest.yml` of each stack. Override them with environment variables or a `.env` file next to that file.

| Service | CPU | Memory | Variables |
|---|---|---|---|
| Identity | 0.5 | 256M | `IDENTITY_CPUS`, `IDENTITY_MEMORY` |
| Manufacturer | 1 | 512M | `MANUFACTURER_CPUS`, `MANUFACTURER_MEMORY` |
| Agency | 1 | 512M | `AGENCY_CPUS`, `AGENCY_MEMORY` |
| Sync, Sales, Payment | 0.5 | 256M | `SYNC_CPUS`, `SYNC_MEMORY`, and the same for `SALES_` and `PAYMENT_` |

```powershell
$env:AGENCY_CPUS="2"; $env:AGENCY_MEMORY="1G"; docker compose -f docker/agency/docker-compose.yml -f docker/agency/docker-compose.loadtest.yml up -d
```

The override also:

- **Turns off rate limiting** (`RateLimiting__Enabled=false`). Every k6 request comes from one IP, so the per-IP limits (100 requests per minute, 5 logins per 15 minutes) would answer most of the test with `429`.
- **Extends tokens to 8 hours** (`Jwt__ExpirationMinutes=480`), because tokens are fetched once at the start.

.NET reads the container limits, so its thread pool and GC heap (75% of the memory limit by default) size themselves like on a small server.

Optionally:

- **SQL Server** is limited in each stack's `docker-compose.yml` (2 CPUs, 2 GB). Change it with `SQL_CPUS` and `SQL_MEMORY` to decide whether the database should be the bottleneck.
- **Docker Desktop's total** CPU and memory (the WSL2 VM) can be capped in `%UserProfile%\.wslconfig`:

  ```ini
  [wsl2]
  processors=4
  memory=6GB
  ```

  Run `wsl --shutdown` afterwards for it to take effect.

## Script options

Pass options with `-e NAME=value`, e.g. `k6 run -e PEAK_VUS=400 -e STAGE=3m tests/LoadTests/stress.js`.

| Option | Default | Meaning |
|---|---|---|
| `PEAK_VUS` | `200` | Peak virtual users |
| `STAGE` | `2m` | Length of each of the 6 stages |
| `WRITE_RATIO` | `0.2` | Share of iterations that write instead of read |
| `AGENCIES` | `4` | Agency accounts. Each virtual user sticks to one, spreading load over both Agency shards. |
| `THINK_MS` | `300` (`0` with `RATE`) | Maximum random pause per iteration, in milliseconds |
| `RATE` | off | Constant-rate mode instead of the ramp: target HTTP requests per second |
| `DURATION` | `24h` | How long constant-rate mode runs |
| `MAX_VUS` | `2 × RATE`, between 100 and 1000 | Requests in flight in constant-rate mode. Past it, k6 counts dropped requests instead of opening more connections. Raise it only if requests are dropped while latency is still low. |
| `IDENTITY_URL` | `http://localhost:5101` | |
| `MANUFACTURER_URL` | `http://localhost:5102` | |
| `AGENCY_URL` | `http://localhost:5103` | |

## What the test does

**Setup** runs once per test. It registers fresh accounts: one manufacturer, with a profile, 3 models and 3 variants, plus `AGENCIES` agencies with profiles. It then logs each one in and shares the tokens with every virtual user. If setup gets a `429`, the APIs were started without the load-test override.

**Load profile** (ramping virtual users, each stage `STAGE` long):

```
ramp to 25% → ramp to 50% → hold 50% → ramp to 100% → hold 100% → ramp down to 0 (recovery)
```

**Each iteration** picks one action:

| Share | Action |
|---|---|
| reads (80%) | One random GET: agency inventory, transactions, customers or profile; Manufacturer catalog, vehicles, models (with stock counts) or buy requests |
| writes × 40% | Create a customer |
| writes × 30% | Manufacturer adds a vehicle, then the agency imports it (Agency calls Manufacturer over HTTP) |
| writes × 30% | The same, then the agency creates a customer and sells the vehicle |

Every run adds data to the databases: `k6-` accounts plus the vehicles, imports, customers and sales they create.

## Reading the results

k6 prints a summary at the end, with p95 and p99 latency per endpoint (`{ endpoint:import }` and so on).

- **Capacity:** find the stage where `http_reqs` per second stops growing while p95/p99 latency keeps climbing. That point is the capacity of the APIs under these limits.
- **Look at p95/p99, not the average.** The average hides the slow requests users actually notice.
- **Errors (`http_req_failed`, `checks`):**
  - `429`: rate limiting is still on.
  - `5xx` or timeouts: real failures under load.
  - `503` on `import`: the Agency service could not reach the Manufacturer service.
- **Thresholds** mark where the test went over the targets: under 1% errors, p95 under 1 s and p99 under 2.5 s overall, and p95 under 2 s for each endpoint. A stress test is expected to cross them near the peak. k6 then exits with a non-zero code, but the summary is still complete.
- **Recovery:** after the ramp-down stage, latency should return to normal. If it doesn't, something is still saturated.

While the test runs, watch the APIs:

```powershell
docker stats supadupa-identity-1 supadupa-manufacturer-1 supadupa-agency-1 sqlserver
```

| What you see | What it means |
|---|---|
| CPU pinned at the limit | The API is CPU-bound. |
| Memory near the limit | Expect heavy garbage collection, or the container being killed for running out of memory. |
| Latency climbing while CPU is under the limit | The bottleneck is elsewhere: SQL Server, locks, connection pools, or the Manufacturer service when testing Agency. |

For deeper runtime metrics, use `dotnet-counters`. Watch:

- thread-pool queue length
- GC heap size and % time in GC
- requests per second
- `System.Net.Http` for Agency's calls to Manufacturer

The runtime images don't include `dotnet-counters`. Copy the Linux single-file build into the container and run it with `docker exec` as the app's user.
