# 🔭 Observability

Logs, traces and metrics of all APIs, in one place: **Kibana**.

```mermaid
flowchart LR
    API["🧩 APIs"] -- "📄 logs<br/>🔗 traces<br/>📈 metrics" --> C["OpenTelemetry<br/>Collector"]
    C --> A["APM Server"]
    A --> E[("Elasticsearch")]
    D["🐳 Docker"] -- "📈 CPU, memory, disk" --> H["Hardware<br/>collector"]
    H --> E
    E --> K["🖥️ Kibana"]
```

🛠️ **How is this set up?** 👉 [How logs get from your API to Kibana](logging-setup.html), step by step.

| | Question it answers | Go to |
|---|---|---|
| 📄 **Logs** | What happened? | [Logs](#-logs) |
| 🔗 **Traces** | Where did the time go? | [Traces](#-traces) |
| 📈 **Metrics** | How busy is it? | [Metrics](#-metrics) |

## 🚀 Start

```bash
cd src/Observability
cp .env.example .env      # then change every password in it
docker compose up -d      # ready after about 3 minutes
```

| Open | Address | Login |
|---|---|---|
| 🖥️ Kibana | http://localhost:15601 | `elastic` / `ELASTIC_PASSWORD` from `.env` |
| 🗄️ Elasticsearch | http://localhost:19200 | same |
| 📥 Collector, for the APIs | `localhost:14317` (gRPC), `localhost:14318` (HTTP) | none |

| Stop | Command |
|---|---|
| ⏸️ Keep the data | `docker compose stop` |
| 🗑️ Delete the data (needed to change passwords) | `docker compose down -v` |

> Monitoring off? The APIs keep working. They still log to the console.

## 📄 Logs

Kibana → ☰ → **Discover** → data view **All logs**. New to it? 👉 [Guide with screenshots](kibana-guide.html#logs), clicks only.

**Search bar (KQL)**

| Find | Query |
|---|---|
| One service | `service.name : "agency-api"` |
| ⚠️ Problems | `log.level : ("Warning" or "Error" or "Fatal")` |
| Text in the message | `message : *LoginQuery*` |
| Failed requests of one URL | `labels.RequestPath : "/api/imports" and numeric_labels.StatusCode >= 500` |
| One request, in all services | `trace.id : "<trace.id>"` |

**Count and group (ES|QL)**

```sql
FROM logs-apm*
| WHERE log.level IN ("Warning", "Error")
| STATS count = COUNT(*) BY service.name, log.level
| SORT count DESC
```

**Fields**

| Field | Holds |
|---|---|
| `service.name` | `identity-api`, `manufacturer-api`, `agency-api`, `sync-api`, `sales-api`, `payment-api`, `loadtest-api` |
| `log.level` | `Information`, `Warning`, `Error`, `Fatal` |
| `message` | The log text |
| `trace.id` | The request it belongs to |
| `labels.*`, `numeric_labels.*` | Values from the log template: `{QueryName}` → `labels.QueryName` |

## 🔗 Traces

One request, step by step, through every service and SQL query.
👉 [Example: why do imports fail?](kibana-guide.html#traces)

## 📈 Metrics

Numbers over time: open requests, memory, CPU, response time.
👉 [Example: why did it wait?](kibana-guide.html#metrics) · 🖥️ [Hardware use dashboard](http://localhost:15601/app/dashboards#/view/hardware-use)

> The guides are HTML files. Open them in a browser; GitHub shows only their source.

## ⚙️ Settings

| Change | Where |
|---|---|
| Ports, passwords, versions | `.env` |
| Where an API sends its data | `Observability:OtlpEndpoint`. Empty = console only. In the stacks in `docker/`: `OTLP_ENDPOINT` |
| How much is logged | `Serilog:MinimumLevel` in `appsettings.json` |
| The name of a service | `Observability:ServiceName` |
| How long data is kept (7 days) | `elasticsearch/setup.sh` |
| The dashboard | `kibana/hardware-use.json`, loaded at every start |

> Changed `OTLP_GRPC_PORT`? Change it for the APIs too.

## 🩺 Problems

| Problem | Try |
|---|---|
| Kibana is empty | Choose a longer time range |
| Still empty | `docker compose ps -a`: `setup` must show `Exited (0)` |
| | `docker compose logs otel-collector apm-server` |
| No CPU, memory or disk | `docker compose logs hardware-collector` |
| An API can't reach the collector | In Docker it needs `http://host.docker.internal:14317`, not `localhost` |
