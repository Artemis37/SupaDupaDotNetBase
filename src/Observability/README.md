# Observability: centralized logs, traces and metrics

The APIs send their **logs, traces and metrics** over OTLP to an
**OpenTelemetry Collector**. The collector forwards them to **Elastic APM Server**, which stores them in **Elasticsearch**,
and you look at everything in **Kibana**. A second collector reads the CPU, memory and disk use of every service from Docker.
This folder is the monitoring stack, a separate Docker Compose project from the APIs.

## See the hardware use of a load test

1. Start the monitoring (below), then run the load test under **Lab → Load tests**. Kibana isn't needed for the load test itself.
2. Open **Hardware use**: http://localhost:15601/app/dashboards#/view/hardware-use
3. Set the time of the load test at the top right. **Lab → Load tests** shows when it started and how long it ran.

| What you see | What it means |
|---|---|
| CPU used, of the limit, at 100%, and CPU held back above 0 | The service wanted more CPU than it may use |
| Memory used, of the limit, near 100% for an API | It is running out. Docker then moves part of its memory to disk, which makes it slow, and stops it only when that is full too |
| Memory used, of the limit, high for a database server | Normal. SQL Server keeps all the memory it can get |
| Many disk reads for a database server | Its data doesn't fit in its memory |
| Slow responses, and nothing above is busy | The requests wait for something else, often for each other in a database. Look in Query Store in SSMS, which is on in all seven databases |
| Request steps kept or Log lines kept, below 99% | The monitoring couldn't keep up yet, or lost some. Those requests can't be looked up. CPU, memory and disk are still right. Opened Swagger pages count as lost too, because they never have steps or log lines |

Memory is what a service really needs, without the files the system keeps in spare memory. Memory that Docker moved to its swap
space on disk isn't counted. A gap in a line means there was no measurement: the service or the monitoring wasn't running.

**Make enough memory free first.** The monitoring needs 2.5 GB, and the services may use up to 7 GB in load-test mode, while Docker
has 7.6 GB here. If it runs short, Docker moves the memory of idle containers to disk, the databases' too, and every result gets
worse. Another project's monitoring (`obs-*`, about 1.6 GB) can be stopped by hand and started again afterwards. Its data stays:

```powershell
docker stop obs-grafana obs-otel-collector obs-apm-server obs-elasticsearch
```

```powershell
docker start obs-elasticsearch obs-apm-server obs-otel-collector obs-grafana
```

### What the monitoring costs

The same load test, 1 minute at a target rate of 1,000 requests per second, on 2026-12-28 with everything on this computer running:

| | Reached rate |
|---|---|
| With monitoring | 135 and 166 requests per second |
| Without monitoring | 122 and 172 requests per second |

There is no difference to be seen: two runs without any change already differ by 50. One run is therefore not enough to compare
two settings either. Repeat each a few times.

It kept the steps and log lines of all 60,000 requests in a minute at 1,000 light requests per second (`GET /api/agencies/me`
without a login), also right after a time without monitoring. Requests that log long errors take more. If the monitoring falls
behind, wait a minute and refresh.

## Design

```mermaid
flowchart LR
    subgraph APIs["APIs (dotnet run or compose stacks in docker/)"]
        direction TB
        S["Serilog<br/>console + OpenTelemetry sink"]
        O["OpenTelemetry .NET<br/>traces + metrics"]
    end

    S -- "logs (OTLP gRPC)" --> C
    O -- "traces, metrics (OTLP gRPC)" --> C
    D["Docker: CPU, memory, disk<br/>of every service"] -- "every 2 s" --> H["Hardware collector"]
    H --> E

    C["OpenTelemetry Collector<br/>:14317 gRPC / :14318 HTTP<br/>memory_limiter, batch, retry"]
    C -- "OTLP + secret token" --> A["Elastic APM Server<br/>OTLP → Elastic APM data,<br/>latency / throughput / error metrics"]
    A -- "apm_writer user" --> E[("Elasticsearch")]
    K["Kibana :15601<br/>Hardware use, APM UI, Discover, ES|QL, Lens"] --> E
```

| Piece | Role |
|-------|------|
| **APIs** (`src/Shared/Shared.Web/Extensions/ObservabilityExtensions.cs`, wired in by `AddServiceDefaults`) | **Logs:** Serilog (console + OpenTelemetry sink) with `trace.id`/`span.id` on every event, plus one request log line per HTTP request. **Traces:** ASP.NET Core, HttpClient (Agency → Manufacturer) and SQL Server queries. **Metrics:** ASP.NET Core/Kestrel, HttpClient, .NET runtime (GC, thread pool, memory, CPU). All three carry `service.name` (`identity-api`, `manufacturer-api`, `agency-api`, `sync-api`, `sales-api`, `payment-api`, `loadtest-api`), `service.version` and `deployment.environment.name`. |
| **OpenTelemetry Collector** | The only endpoint the APIs know. Batches data, refuses it under memory pressure, and retries while APM Server or Elasticsearch restart. Exporters can be swapped here without touching the APIs. |
| **Hardware collector** | Reads the numbers of this project's containers from Docker, gives them the names of the services, turns counters into "per second", and writes them straight to Elasticsearch. A flood of request details can't push them out. It can control Docker (known problem 20). |
| **APM Server** | Converts OTLP into Elastic APM data and computes the per-service latency, throughput and failure-rate metrics that the Kibana APM UI is built on. |
| **Elasticsearch / Kibana** | Storage and UI. Security is on (users and passwords), TLS is off (local development). |

Where the data ends up (all are data streams, so query them with the patterns on the left):

| Signal | Index pattern | Examples |
|--------|---------------|----------|
| Logs | `logs-apm*` (`logs-apm.app.<service>-default`) | Serilog events: `message`, `log.level`, `service.name`, `trace.id`. Message-template properties go to `labels.*` (text) and `numeric_labels.*` (numbers), e.g. `labels.QueryName`, `numeric_labels.StatusCode` |
| Traces | `traces-apm*` | `processor.event: transaction` (incoming requests) and `span` (SQL, HTTP calls) |
| App metrics | `metrics-apm.app.*` | `http.server.request.duration`, `dotnet.process.memory.working_set`, `dotnet.gc.collections`, `kestrel.active_connections` |
| Hardware | `metrics-hardware*` | `container.cpu.usage.total` and `container.cpu.throttling_data.throttled_time` (per second, in billionths), `container.cpu.limit`, `container.memory.anon`, `container.memory.usage.limit` (bytes), `container.blockio.io_service_bytes_recursive` (bytes per second, `operation` is `read` or `write`) |
| APM metrics | `metrics-apm.transaction.*`, `metrics-apm.service_*` | Computed by APM Server for the APM UI |

**What happens when the stack is down:** the APIs keep working. Logs still go to the console, and telemetry export is
batched in the background and dropped when the collector can't be reached. Request latency doesn't change.

**No Logstash:** Serilog already sends structured events, and the collector does the buffering, retrying and
filtering Logstash would do. Logstash has no built-in OTLP input either. It can be added later for sources that don't
speak OpenTelemetry (syslog, plain log files).

## Start the stack

```bash
cd src/Observability
cp .env.example .env      # then change every password in .env (it is git-ignored)
docker compose up -d
```

`.env` holds the passwords (`ELASTIC_PASSWORD`, `KIBANA_SYSTEM_PASSWORD`, `APM_WRITER_PASSWORD`, `HARDWARE_WRITER_PASSWORD`), the collector-to-APM
`APM_SECRET_TOKEN`, Kibana's encryption key, the image versions and the host ports. The passwords are applied when the stack
is first created (the one-shot `setup` container sets the `kibana_system` password and creates the `apm_writer` and `hardware_writer` users).

| What | Where |
|------|-------|
| Kibana | http://localhost:15601, user `elastic`, password `ELASTIC_PASSWORD` |
| Elasticsearch | http://localhost:19200 (same credentials) |
| OTLP for the APIs | gRPC `localhost:14317`, HTTP `localhost:14318` |

These aren't the usual ports, so that another project's monitoring can run at the same time. They are open on this computer only.
All containers together use at most 2 CPUs and 2.5 GB. Everything needs about three minutes to start. If a port is already taken, change `ES_PORT`, `KIBANA_PORT`,
`OTLP_GRPC_PORT` or `OTLP_HTTP_PORT` in `.env`. The APIs have to follow a new
`OTLP_GRPC_PORT`: set `OTLP_ENDPOINT` in the `.env` files of the stacks in `docker/`, and `Observability__OtlpEndpoint` for `dotnet run`.

Then start the APIs as usual:

- **`dotnet run`:** `appsettings.Development.json` points at `http://localhost:14317`.
- **`docker/manufacturer` and `docker/agency`:** the containers send to `http://host.docker.internal:14317` (override with `OTLP_ENDPOINT`).
  Both stacks start and stop independently.

```bash
docker compose stop        # stop, keep the data
docker compose down -v     # remove everything, including the Elasticsearch volume (needed to change the passwords)
```

### Settings in the APIs

| Setting | Default | Notes |
|---------|---------|-------|
| `Observability:OtlpEndpoint` | `http://localhost:14317` in `appsettings.Development.json`, empty elsewhere | OTLP **gRPC** endpoint of the collector. Empty = no export (console logs only, tracing and metrics off). Env var: `Observability__OtlpEndpoint`. |
| `Observability:ServiceName` | application name in kebab case (`identity-api`) | Overrides `service.name`. |
| `Serilog:MinimumLevel` | `Information`, ASP.NET Core / EF Core SQL / HttpClient at `Warning` (`appsettings.json`) | Applies to the console and to Elasticsearch. Set `Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore.Database.Command` to `Information` to log SQL commands. |

## Query the logs

**Kibana → Discover**, data view **APM** (created automatically; it covers all APM logs, traces and metrics). Add
`data_stream.type : "logs"` to see only logs, and add the columns `service.name`, `log.level` and `message`. KQL examples:

```text
data_stream.type : "logs" and service.name : "agency-api"
data_stream.type : "logs" and log.level : ("Error" or "Warning")
data_stream.type : "logs" and message : *LoginQuery*
trace.id : "41307710d22582611e02d69c11871bd4"            # everything for one request: logs, transaction and spans
labels.RequestPath : "/api/imports" and numeric_labels.StatusCode >= 500
labels.QueryName : "LoginQuery"                          # any Serilog property, e.g. {QueryName}
```

Or switch Discover to **ES|QL** (no data view needed):

```sql
FROM logs-apm*
| WHERE service.name == "identity-api" AND log.level IN ("Warning", "Error")
| KEEP @timestamp, log.level, message, trace.id
| SORT @timestamp DESC
| LIMIT 50
```

```sql
FROM logs-apm* | STATS count = COUNT(*) BY service.name, log.level
```

The logs of a single service are also under **Observability → APM → Services → *service* → Logs**.

## See traces

**Observability → APM → Services** lists the APIs, each with latency,
throughput and failed-transaction rate.

- **Transactions:** pick an endpoint (e.g. `POST api/Auth/login`) to open a **trace sample**. The **Timeline** tab
  shows the request waterfall: the incoming request, its SQL queries (`SELECT [Accounts]`, with the statement) and, for
  Agency imports, the HTTP call to Manufacturer, followed by Manufacturer's own transaction in the same trace.
- **Logs tab of the trace sample:** the Serilog lines written during that request.
- **Service map / Dependencies:** Agency → Manufacturer → SQL Server, with latency per dependency.

**From a log line to its trace:** copy `trace.id` from the log document in Discover and open
`http://localhost:15601/app/apm/link-to/trace/<trace.id>`, which lands on the transaction with that trace selected.
Going the other way, use **Open full trace in Discover** on a trace sample, or filter Discover on `trace.id`.

## See metrics

- **Request metrics** (latency percentiles, throughput, failure rate, slowest endpoints, SQL and HTTP dependencies): the
  APM service **Overview**, **Transactions** and **Dependencies** tabs.
- **Runtime and server metrics** (`metrics-apm.app.*`): build charts in **Lens** (**Visualize Library → Create → Lens**,
  data view **APM**), or use ES|QL. The APM **Metrics** tab stays empty for OpenTelemetry .NET services; it is built for
  Elastic's own agents.

```sql
FROM metrics-apm.app.*
| WHERE dotnet.process.memory.working_set IS NOT NULL
| STATS working_set_mb = MAX(dotnet.process.memory.working_set) / 1048576
    BY service.name, minute = BUCKET(@timestamp, 1 minute)
| SORT minute DESC
```

```sql
FROM traces-apm*
| WHERE processor.event == "span" AND span.type == "db"
| STATS calls = COUNT(*), avg_ms = AVG(span.duration.us) / 1000 BY service.name, span.name
| SORT calls DESC
```

Useful metric fields: `http.server.request.duration` and `http.client.request.duration` (histograms, by
`labels.http_route` / `labels.http_response_status_code`), `http.server.active_requests`, `kestrel.active_connections`,
`dotnet.process.memory.working_set`, `dotnet.process.cpu.time`, `dotnet.gc.collections` (by
`labels.gc_heap_generation`), `dotnet.gc.pause.time`, `dotnet.thread_pool.queue.length`, `aspnetcore.rate_limiting.requests`.
Metrics are exported every 5 seconds. Response times are counted in 260 groups up to 5 minutes, so they are at most 5% off.

The dashboard is `kibana/hardware-use.json`, written to Kibana at every start of the monitoring. To change it for good, change that
file. To try something, save a copy under another name in Kibana.

## Troubleshooting

- **No data:** `docker compose ps -a` (the `setup` container should show `Exited (0)`), then `docker compose logs otel-collector apm-server`.
  The APIs log nothing when export fails, by design.
- **API containers can't reach the collector:** check that port 14317 is published (`docker compose ps otel-collector`)
  and that `Observability__OtlpEndpoint` is `http://host.docker.internal:14317`.
- **Old data:** everything is removed after 7 days (`elasticsearch/setup.sh`). It goes per day, so it can stay up to 8.
- **No hardware numbers:** `docker compose logs hardware-collector`.
