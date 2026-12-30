# Load tests (k6)

[k6](https://k6.io) runs on your machine with no limits. The three APIs run in Docker with capped CPU and memory, so the test measures how they behave on small hardware.

| File | Purpose |
|---|---|
| [`stress.js`](stress.js) | The k6 stress script: logs in once, then sends a mix of reads and writes to all three APIs. |
| [`load-test.js`](load-test.js) | `stress.js` at a fixed rate, for **Lab → Load tests**. |
| `docker-compose.loadtest.yml` in [`docker/manufacturer`](../../docker/manufacturer/docker-compose.loadtest.yml) and [`docker/agency`](../../docker/agency/docker-compose.loadtest.yml) | Compose overrides that limit each API's CPU and memory and turn off rate limiting. |

## Prerequisites

- **k6**, only for the ramp below: `winget install GrafanaLabs.k6`. Open a new terminal afterwards so `k6` is on the PATH.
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

### Fixed rate

<!-- @BR-admin-load-test-028 -->
Run fixed-rate load tests from the test UI: log in as the admin and open **Lab → Load tests**. The page turns load-test
mode on, sets the hardware limits, and starts, follows and stops the test. The LoadTest service
([`src/Services/LoadTest`](../../src/Services/LoadTest)) runs k6 for it, so k6 doesn't have to be installed.
Start its stack once:

```powershell
docker pull grafana/k6:2.4.0
docker compose -f docker/loadtest/docker-compose.yml up --build -d
```

A fixed rate doesn't slow down when the API does: k6 starts requests on schedule whatever the response times. So it
is the way to find the API's limit:

- **Below the limit:** response times stay flat and the reached rate matches the target rate.
- **At the limit:** p95 and p99 climb, and requests are **dropped**: k6 could not start them because too many earlier
  ones were still waiting for an answer.
- **Failed** requests were sent, but got an error or no answer.

Try increasing rates (50, 100, 150…). The highest one that still meets your latency target is the capacity at the
current limits.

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
| `RATE`, `DURATION` | off | Fixed rate instead of the ramp. Set by the LoadTest service. |
| `MAX_VUS` | `2 × RATE`, between 100 and 1000 | Requests in flight in constant-rate mode. Past it, k6 counts dropped requests instead of opening more connections. Raise it only if requests are dropped while latency is still low. |
| `IDENTITY_URL` | `http://localhost:5101` | |
| `MANUFACTURER_URL` | `http://localhost:5102` | |
| `AGENCY_URL` | `http://localhost:5103` | |

## What the test does

**Setup** runs once per test. It registers fresh accounts: 5 manufacturers named after real brands (Audi, BMW, Mercedes-Benz, Toyota, Ford), each with a profile and 3 real models with one variant each, plus `AGENCIES` agencies with profiles. The cars are listed in `BRANDS` in [`stress.js`](stress.js). It then logs each one in and shares the tokens with every virtual user. If setup gets a `429`, the APIs were started without the load-test override.

**Load profile** (ramping virtual users, each stage `STAGE` long):

```
ramp to 25% → ramp to 50% → hold 50% → ramp to 100% → hold 100% → ramp down to 0 (recovery)
```

**Each iteration** picks one action:

| Share | Action |
|---|---|
| reads (80%) | One random GET: agency inventory, transactions, customers or profile; Manufacturer catalog, vehicles, models (with stock counts) or buy requests |
| writes × 40% | Create a customer |
| writes × 30% | A random manufacturer adds a vehicle, then the agency imports it (Agency calls Manufacturer over HTTP) |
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
docker stats supadupa-manufacturer-identity-1 supadupa-manufacturer-manufacturer-1 supadupa-agency-agency-1 supadupa-manufacturer-sql-manufacturer-1 supadupa-agency-sql-agency-1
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
