---
doc-id: 2026-12-28-hardware-view
status: ready
---

# Technical Design: Hardware use in Kibana

Spec: `docs/agentic-workflow/specs/2026-12-28-hardware-view.md`

## 1. Overview

The monitoring in `src/Observability` gets its own ports and hardware limits, a second collector that reads CPU, memory and disk per container from Docker, and one ready-made Kibana dashboard, "Hardware use". The APIs send their response times every 5 seconds instead of every 60.

## 2. Context & High-Level Architecture

```mermaid
flowchart LR
    subgraph services["Services of this project"]
        A["Six APIs"]
        D["Two database servers"]
        K6["Load generator"]
    end
    A -- "logs, traces, response times<br/>127.0.0.1:14317" --> C["Collector"] --> S["APM Server"] --> E[("Elasticsearch")]
    services -. "CPU, memory, disk" .-> DK["Docker"]
    DK -- "every 2 s" --> H["Hardware collector"] --> E
    E --> K["Kibana 127.0.0.1:15601<br/>dashboard 'Hardware use'"]
```

### Checked before designing

A temporary copy of this setup ran on this computer with the real APIs.

| Question | Answer |
|---|---|
| Does Docker give the numbers per container? | Yes: CPU, time held back by the limit, memory, limits, disk bytes. The network is left out |
| Is "no limit" recognisable? | CPU: the number is missing. Memory: Docker reports all memory it has, which isn't a whole number of MB, so it is dropped |
| Do both monitorings run together? | Yes, on ports 14317, 14318, 15601 and 19200 |
| Does it fit in 2 CPUs and 2.5 GB? | Yes, also at 1,000 light requests per second. With 900 MB Kibana crashed; with 1000 MB it starts in about 2 minutes. |
| Can the dashboard live in the repo? | Yes. Kibana 9.5 accepts it as readable JSON and checks it |
| Why did nothing of this project reach the other monitoring? | Nothing listens on port 4317, where the APIs send |

## 3. Proposed Solution

### Architecture decisions

- `ADR-hardware-view-001`: the monitoring listens on 14317, 14318, 15601 and 19200, on `127.0.0.1` only, and these are the new defaults everywhere
  - Why: both monitorings run without changing the other. Containers still reach it through `host.docker.internal`.
  - Accepted: bookmarks to `localhost:5601` have to change.
- `ADR-hardware-view-002`: CPU, memory and disk go through their own collector straight to Elasticsearch, not through the APIs' collector and APM Server
  - Why: a flood of request details can't push the hardware numbers out. It also gives them a user that may write nothing else.
  - Accepted: one more container (170 MB), and read access to Docker that in practice is full control, like known problem 20.
- `ADR-hardware-view-003`: the collector gives each container the name of its service and adds up containers of the same service
  - Why: a replaced container continues the same line, and the monitoring's five containers show as one. Docker's counters become "per second" in the collector, which drops the first value after a start, so there is no false peak.
  - Accepted: a container's first 2 seconds are missing.
- `ADR-hardware-view-004`: Docker is read every 2 seconds, and charts show steps of 5
  - Why: every step gets at least one measurement even if one is late.
  - Accepted: above 80 minutes Kibana makes the steps wider.
- `ADR-hardware-view-005`: the APIs measure response time in 260 narrow groups, from 1 ms to 5 minutes, and send it every 5 seconds
  - Why: .NET's standard groups end at 10 seconds, so a 55-second request would show as 10. The numbers don't depend on request details being kept.
  - Accepted: up to 5% off, and a few more numbers per API every 5 seconds. An exponential histogram would need no list of groups, but APM Server drops it without a message.
- `ADR-hardware-view-006`: the dashboard is a JSON file that a one-time container writes to Kibana at every start of the monitoring
  - Why: it is there after the first start and has a history in git.
  - Accepted: changes made to it in Kibana are overwritten. A copy under another name is not.
- `ADR-hardware-view-007`: every chart has one fixed series per service instead of splitting by name
  - Why: Kibana only leaves a gap for missing measurements this way. Each service also keeps its colour and its place.
  - Accepted: a new service has to be added to the file.
- `ADR-hardware-view-008`: Elasticsearch removes data after 7 days with one setting for all logs, metrics and traces
  - Why: Elastic's own defaults differ, 10 to 90 days, or never.
  - Accepted: data goes per day, so it can stay up to 8 days.
- `ADR-hardware-view-009`: the collector also counts requests, and Kibana compares that with the number of requests that have steps, and the number that have a log line
  - Why: the only way to see that details were lost, because the APIs drop them silently. Both, because they travel separately: in a test, all steps arrived while the log lines were stuck.
  - Accepted: around the edges of the chosen period the share can be slightly off 100%.

### Component Design

Limits, together 2 CPUs and 2560 MB: Elasticsearch 0.9 / 1060 MB (512 MB heap), Kibana 0.45 / 1000 MB, APM Server 0.35 / 170 MB, collector 0.2 / 160 MB, hardware collector 0.1 / 170 MB. The one-time containers run only at the start.

Names in Elasticsearch, data stream `metrics-hardware.otel-default`:

| Field | Meaning |
|---|---|
| `service.name` | `identity-api` … `payment-api`, `manufacturer-database`, `agency-database`, `load-generator`, `monitoring` |
| `container.cpu.usage.total` | CPU per second, in billionths (1,000,000,000 = one full CPU) |
| `container.cpu.throttling_data.throttled_time` | Time held back per second, in billionths of a second, all threads added up |
| `container.cpu.limit` | CPU limit. Missing without a limit |
| `container.memory.anon`, `container.memory.usage.limit` | Memory without file cache, and the limit, in bytes |
| `container.blockio.io_service_bytes_recursive` | Bytes per second, `operation` is `read` or `write` |

Response time: `http.server.request.duration` (seconds) and `http.server.request.duration_count` in `metrics-apm.app.*`.

### API Contracts

N/A: no API changes.

### Data Model / Database Changes

N/A: no SQL changes.

### UI design

No page of this project. The Kibana dashboard has: a short explanation, the share of request steps and log lines kept, a table per service (use and limits), and charts for response time (p95, p99), CPU (of the limit, and in CPUs), CPU held back, memory (of the limit, and in MB), disk read, and disk written. All follow the period chosen at the top.

## 4. Alternatives Considered

- **Elastic's own Metricbeat or Elastic Agent.** Ready-made dashboards, but another program of several hundred MB, and its percentages are of the whole computer, not of the limit.
- **The APIs measure themselves.** No access to Docker needed, but nothing for the database servers and no time held back.
- **ES|QL charts.** Shorter to write, but they connect lines across missing measurements.

## 5. Implementation Map

| Action | File | What | BR/ADR |
|---|---|---|---|
| Modify | `src/Observability/docker-compose.yml`, `.env.example` | Ports, limits, hardware collector, dashboard container | ADR-001, ADR-002 |
| Create | `src/Observability/hardware-collector/config.yaml` | Read, name, add up, write | ADR-003, ADR-004 |
| Modify | `src/Observability/otel-collector/config.yaml` | Count requests | ADR-009 |
| Modify | `src/Observability/elasticsearch/setup.sh` | Writer user, 7 days | ADR-008 |
| Create | `src/Observability/kibana/hardware-use.json`, `kibana/setup.sh` | The dashboard | ADR-006, ADR-007 |
| Modify | `src/Shared/Shared.Web/Extensions/ObservabilityExtensions.cs` | Response time every 5 seconds | ADR-005 |
| Modify | `docker/*/docker-compose.yml`, six `appsettings.Development.json` | Port 14317 | ADR-001 |
| Modify | READMEs, `kibana-guide.html`, `capacity.md`, `known-problems.md` | Docs | |

(ADR numbers are short for `ADR-hardware-view-NNN`.)

## 6. Test Strategy

- Automated: the existing tests, a new test that the APIs measure a request longer than 10 seconds correctly, and `docker compose config` plus the collectors' own `validate`.
- On the running system: compare Kibana with `docker stats`; switch load-test mode on and off; stop one API; stop and start the monitoring during a load test; the same load test with and without monitoring.

## 7. Risks & Mitigations

| Risk | Mitigation |
|---|---|
| Docker runs out of memory during a load test | The README says how much must be free and which containers can be stopped by hand |
| The monitoring can't store all details at a high rate | Hardware numbers have their own way in; the dashboard shows the share kept |
| One oversized batch of log lines blocks all later ones of that API | The collector accepts 16 MB instead of 4 MB |
| The monitoring slows the APIs down | Its own limits; the difference is measured and written down |

## 8. Cross-Cutting Concerns

- **Security:** all ports on this computer only, passwords in a git-ignored `.env`. The hardware collector can control Docker; it is added to known problem 20.
- **Independence:** LoadTest doesn't know the monitoring. The APIs drop what they can't send.
- **Rollout:** the APIs have to be built and restarted once.

## 9. Open Questions

None. OQ-03 of the spec is answered.
