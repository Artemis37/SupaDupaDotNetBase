# Stress tests (k6)

[k6](https://k6.io) runs on your machine with no limits. The three APIs run in Docker with capped CPU and memory, so the test measures how they behave on small hardware.

| File | Purpose |
|---|---|
| [`stress.js`](stress.js) | The k6 stress script: logs in once, then sends a mix of reads and writes to all three APIs. |
| [`../../docker-compose.loadtest.yml`](../../docker-compose.loadtest.yml) | Compose override that limits each API's CPU and memory and turns off rate limiting. |

## Prerequisites

- **k6:** `winget install GrafanaLabs.k6`. Open a new terminal afterwards so `k6` is on the PATH.
- **SQL Server** running, with the Liquibase changelogs applied (see [`src/Database/README.md`](../../src/Database/README.md)).
- **Docker Desktop** for the APIs.

## Run

From the repo root:

```powershell
# 1. Start the APIs with limits and rate limiting off
docker compose -f docker-compose.yml -f docker-compose.loadtest.yml up -d

# 2. Run the stress test (about 12 minutes by default)
k6 run tests/LoadTests/stress.js

# 3. Back to the normal stack (no limits, rate limiting on)
docker compose up -d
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

## API limits

The defaults come from `docker-compose.loadtest.yml`. Override them with environment variables or a `.env` file next to the compose files.

| Service | CPU | Memory | Variables |
|---|---|---|---|
| Identity | 0.5 | 256M | `IDENTITY_CPUS`, `IDENTITY_MEMORY` |
| Manufacturer | 1 | 512M | `MANUFACTURER_CPUS`, `MANUFACTURER_MEMORY` |
| Agency | 1 | 512M | `AGENCY_CPUS`, `AGENCY_MEMORY` |

```powershell
$env:AGENCY_CPUS="2"; $env:AGENCY_MEMORY="1G"; docker compose -f docker-compose.yml -f docker-compose.loadtest.yml up -d
```

The override also:

- **Turns off rate limiting** (`RateLimiting__Enabled=false`). Every k6 request comes from one IP, so the per-IP limits (100 requests per minute, 5 logins per 15 minutes) would answer most of the test with `429`.
- **Extends tokens to 8 hours** (`Jwt__ExpirationMinutes=480`), because tokens are fetched once at the start.

.NET reads the container limits, so its thread pool and GC heap (75% of the memory limit by default) size themselves like on a small server.

Optionally:

- **SQL Server** is not limited by this file. Limit it separately to decide whether the database should be a bottleneck, e.g. `docker update --cpus 2 --memory 4g sqlserver`.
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
| `THINK_MS` | `300` | Maximum random pause per iteration, in milliseconds |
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
