---
doc-id: 2026-12-28-hardware-view
status: ready
---

# Hardware View Implementation Plan

> **For agentic workers:** steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** CPU, memory, disk and response time per service in this project's own Kibana.

**Architecture:** see the tech-design. The settings were tried out in a temporary copy first; that copy is the starting point for tasks 1 to 3.

**Tech Stack:** Docker Compose, OpenTelemetry Collector contrib 0.165.0, Elastic 9.5.7, .NET 10.

## Global Constraints

- `NFR-hardware-view-001` (Independence) — Starting, stopping or losing the monitoring never restarts or stops a service or a load test.
- `NFR-hardware-view-002` (Hardware) — The hardware limits of the services stay as they are. The monitoring gets its own: at most 2 CPUs and 2.5 GB of memory.
- `NFR-hardware-view-003` (Accuracy) — The same load test is run once with and once without monitoring, and the difference in reached rate is written down.
- `NFR-hardware-view-004` (Freshness) — A measurement is visible in Kibana within 30 seconds.
- `NFR-hardware-view-005` (Security) — The monitoring is reachable from this computer only, and asks for a login.
- `NFR-hardware-view-006` (Setup) — After the first start, everything this spec shows is there without building it by hand.
- Never stop or change the other project's containers (`obs-*`, `sqlserver`). Never commit a `.env`.

### Task 1: The monitoring next to the other one

**Files:** `src/Observability/docker-compose.yml`, `.env.example`, `elasticsearch/setup.sh`; `docker/{agency,manufacturer,loadtest}/docker-compose.yml`; six `appsettings.Development.json`

**Owns:** `@BR-hardware-view-014`, `@BR-hardware-view-015`, `@BR-hardware-view-017` | `@ADR-hardware-view-001`, `@ADR-hardware-view-008`

- [ ] Ports 14317, 14318, 15601, 19200 on `127.0.0.1`, and the limits from the tech-design
- [ ] `setup.sh` sets 7 days for `metrics@custom`, `logs@custom` and `traces@custom` before any data arrives
- [ ] The APIs send to port 14317 by default
- [ ] Check: `docker compose config -q` for all four stacks; `docker port` shows only `127.0.0.1`; the `obs-*` containers have the same start time as before

### Task 2: CPU, memory and disk

**Files:** create `src/Observability/hardware-collector/config.yaml`; `docker-compose.yml`, `elasticsearch/setup.sh`

**Owns:** `@BR-hardware-view-009`, `@BR-hardware-view-010` | `@ADR-hardware-view-002`, `@ADR-hardware-view-003`, `@ADR-hardware-view-004`

- [ ] The collector, with a user that may only write `metrics-hardware*`
- [ ] Check: every service has a measurement in every 5-second step; no value is negative or a false peak after a restart; the values match `docker stats`

### Task 3: Response time and request count

**Files:** `ObservabilityExtensions.cs`, `src/Observability/otel-collector/config.yaml`, a test in `tests/Shared.Tests`

**Owns:** `@BR-hardware-view-005`, `@BR-hardware-view-012`, `@BR-hardware-view-013` | `@ADR-hardware-view-005`, `@ADR-hardware-view-009`

- [ ] Failing test: a 55-second request is measured as about 55 seconds, not as "more than 10"
- [ ] The exponential histogram and the 5-second interval; the test passes
- [ ] The collector counts requests
- [ ] Check: 300 requests give a count of 300 and 300 requests with details

### Task 4: The dashboard

**Files:** create `src/Observability/kibana/hardware-use.json`, `kibana/setup.sh`; `docker-compose.yml`

**Owns:** `@BR-hardware-view-001`, `@BR-hardware-view-002`, `@BR-hardware-view-003`, `@BR-hardware-view-004`, `@BR-hardware-view-006`, `@BR-hardware-view-007`, `@BR-hardware-view-008`, `@BR-hardware-view-011` | `@ADR-hardware-view-006`, `@ADR-hardware-view-007`

- [ ] The one-time container writes the dashboard after Kibana is ready
- [ ] Check in the browser: all charts have data, a gap where the monitoring was off, names readable

### Task 5: Real load test and docs

**Files:** `src/Observability/README.md`, `kibana-guide.html`, `README.md`, `docs/technical/capacity.md`, `docs/technical/known-problems.md`

**Owns:** `@BR-hardware-view-016`

- [ ] The same load test without and with monitoring; write the difference down, and whether request details were lost
- [ ] Check: the services keep running when the monitoring stops
- [ ] Docs: start, memory needed, which containers can be stopped by hand, what the dashboard shows
