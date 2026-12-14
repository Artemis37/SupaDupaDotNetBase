# SupaDupaBase

A set of independent .NET 10 web API services with CQRS, a decorator pipeline and consistent-hash database sharding.
Built for portability and quick setup; some features are intentionally deferred (see TODOs).

---

## Services

| Service | Responsibility | Database |
|---------|----------------|----------|
| **Identity** (`src/Services/Identity`) | Accounts (Manufacturer or Agency), login, JWT issuing. | One database |
| **Manufacturer** (`src/Services/Manufacturer`) | Manufacturer profile, Model → Variant → Vehicle stock, export catalog, buy requests from agencies. | One database |
| **Agency** (`src/Services/Agency`) | Agency profile, importing vehicles from manufacturers, inventory, customers, sales and transactions. | Sharded (consistent-hash ring) |

Each service follows Clean Architecture (`*.Api` → `*.Application` → `*.Domain` ← `*.Infrastructure`) and can be
deployed on its own. Shared building blocks live in `src/Shared`.

```mermaid
flowchart LR
    Client -->|login| Identity
    Client -->|JWT| Manufacturer
    Client -->|JWT| Agency
    Agency -->|"HTTP: POST api/buy-requests (forwards the JWT)"| Manufacturer

    Identity --> IdentityDb[(Identity DB)]
    Manufacturer --> ManufacturerDb[(Manufacturer DB)]
    Agency --> Ring{{hash ring by AgencyId}}
    Ring --> Shard1[(Agency shard 1)]
    Ring --> Shard2[(Agency shard 2)]
    Ring --> ShardN[(Agency shard N)]
```

### Business flow

1. Register a **Manufacturer** account and an **Agency** account in Identity (`POST api/auth/register`), then log in to get JWTs.
   The token carries the account's role and `tenant_id` (the manufacturer/agency id).
2. The manufacturer creates its profile, models, variants (kinds, with export price) and vehicle units (VIN, color).
3. The agency creates its profile and imports vehicles: `POST api/imports` with `{ "variantId": 1, "quantity": 2 }` or
   `{ "vehicleIds": [10, 11] }`. The Agency service sends a buy request to the Manufacturer service over HTTP; the manufacturer
   checks the remaining stock, marks the units Sold and answers with the vehicle/model/variant details.
   (Accepting/rejecting buy requests by the manufacturer is a TODO; for now a request is accepted when stock is sufficient.)
4. The Agency service stores **its own copies** of the bought vehicles and their model/variant, an `ImportedVehicle` per unit and
   an Import transaction per unit.
5. The agency adds customers and sells vehicles (`POST api/inventory/{id}/sell`), which records a Sale transaction.

Because the Agency service has its own copies, inventory, customers, sales and transactions keep working while the Manufacturer
service is down; only importing returns `503 SERVICE_UNAVAILABLE`. Keeping the copies in sync with the Manufacturer service is a TODO.

### Agency sharding (consistent hashing)

There is no master/lookup database. Each shard is placed on a hash ring many times (virtual nodes); an agency's id is hashed onto
the ring and the agency lives on the first shard found walking clockwise (`Shared.Infrastructure/Sharding/ConsistentHashRing.cs`).
Adding a shard only moves the agencies between the new shard and its neighbours (~1/N of them) instead of reshuffling everything.
Moving existing data when shards are added is not automated yet.

Inside a shard, agency-owned rows (`ImportedVehicles`, `VehicleTransactions`, `Customers`) are filtered to the calling agency
by a global query filter.

---

## Patterns Used

| Pattern | Where |
|--------|--------|
| **Microservices** | Identity, Manufacturer and Agency are separate web APIs with their own databases; they talk over HTTP. |
| **Clean Architecture** | `*.Api`, `*.Application`, `*.Domain`, `*.Infrastructure` per service; dependencies point inward to Domain. |
| **CQRS** | Commands (write) and Queries (read) with separate handlers; dispatch via `Messages`. See [README-DECORATORS.md](README-DECORATORS.md). |
| **Decorators** | `[Logging]`, `[Validation]`, `[Audit]` around command/query handlers. |
| **Repository / Unit of Work** | Repositories per aggregate over one DbContext per request. |
| **Result** | Handlers return `Result` / `Result<T>` instead of throwing for business failures. |
| **Consistent-hash sharding** | Agency databases, keyed by agency id. |
| **Soft delete + audit columns** | `AuditableDbContext` for every `IAuditEntity`. |
| **Optimistic concurrency** | Vehicles (manufacturer) and imported vehicles (agency) cannot be sold twice concurrently. |
| **API response wrapper** | All endpoints return `ApiResponse<T>` (Success, Message, Data, ErrorCode, Timestamp, ValidationErrors). |

---

## User Guide

### Prerequisites

- .NET 10 SDK
- SQL Server (local or remote)
- Liquibase 5 with the SQL Server JDBC driver (to apply the schema by hand)
- A trusted ASP.NET Core development certificate for the HTTPS calls between services:
  `dotnet dev-certs https --trust`

### 1. Configure

`appsettings.json` of each service only holds logging settings. Everything environment-specific is in
`appsettings.Development.json` (development) and must come from environment variables / a secret store in other environments
(e.g. `ConnectionStrings__Manufacturer`, `Jwt__SecretKey`).

| Setting | Services | Notes |
|---------|----------|-------|
| `ConnectionStrings:Identity` | Identity | Full connection string including `Database=...`. |
| `ConnectionStrings:Manufacturer` | Manufacturer | Full connection string including `Database=...`. |
| `Sharding:Shards[]` (`Name`, `ConnectionString`) | Agency | One entry per shard. The **name** is what is hashed onto the ring, so never rename a shard that holds data. |
| `Sharding:VirtualNodesPerShard` | Agency | Points per shard on the ring (default 150). |
| `Services:Manufacturer:BaseUrl` | Agency | URL of the Manufacturer service (`https://localhost:7102` in development). |
| `Jwt` (`SecretKey`, `Issuer`, `Audience`, `ExpirationMinutes`) | all | Must be identical in every service. Identity signs tokens, the others validate them. |
| `Cors:AllowedOrigins` | all | Frontend origins, e.g. `http://localhost:4200`. `*` allows any origin (without credentials). |
| `Observability:OtlpEndpoint` | all | OTLP gRPC endpoint of the OpenTelemetry Collector (`http://localhost:4317` in development). Empty = logs to the console only. See [2d](#2d-centralized-logging-tracing-and-metrics). |
| `Serilog:MinimumLevel` | all | Log levels (`appsettings.json`). |
| `RateLimiting` (`Enabled`, `GlobalPermitLimit`, `AuthPermitLimit`, ...) | all | Optional; defaults are on. |

The services don't create or migrate their databases. The schema is managed by Liquibase (see [3. Database schema](#3-database-schema-liquibase)),
so apply it before starting the services.

### 2. Run

Create the databases and apply the schema with Liquibase; the commands are in [src/Database/README.md](src/Database/README.md).

Then start the three services (each in its own terminal), or use a multi-project start in Visual Studio / Rider:

```bash
dotnet run --project src/Services/Identity/Identity.Api --launch-profile https       # https://localhost:7101
dotnet run --project src/Services/Manufacturer/Manufacturer.Api --launch-profile https # https://localhost:7102
dotnet run --project src/Services/Agency/Agency.Api --launch-profile https           # https://localhost:7103
```

Swagger UI is available at `/swagger` in Development. Each API project has a `.http` file with the whole flow.

### 2b. Run with Docker Compose

`docker-compose.yml` starts the three services; no .NET SDK or dev certificate is needed. SQL Server is not part of the
stack: the services connect to your own SQL Server, by default the one on the host's port 1433 (`host.docker.internal,1433`).
Apply the schema to it with Liquibase first (see [src/Database/README.md](src/Database/README.md)), then:

```bash
docker compose up --build -d
```

| Container | URL |
|-----------|-----|
| Identity | http://localhost:5101/swagger |
| Manufacturer | http://localhost:5102/swagger |
| Agency | http://localhost:5103/swagger |

Inside the compose network the services use plain HTTP (Agency calls `http://manufacturer:8080`). Settings come from
environment variables in the compose file; override `DB_SERVER`, `DB_USER`, `DB_PASSWORD`, `JWT_SECRET_KEY` or
`ASPNETCORE_ENVIRONMENT` from your shell or a `.env` file.

Try the outage behaviour with `docker compose stop manufacturer`: Agency's inventory, customers and sales keep working and
imports return `503` until `docker compose start manufacturer`.

**From Visual Studio:** right-click the **docker-compose** project → **Set as Startup Project**, then press **F5**. Visual Studio
builds the images, starts the same stack (Docker Desktop must be running) with the debugger attached to all three services,
and opens the Identity Swagger page. It uses the same `supadupa` stack name as the command line, so the containers and
database volume are shared; a Visual Studio **Clean**/**Rebuild** stops the stack. Stop any stack started from the terminal
before pressing F5, otherwise the ports are already taken.

Each API also has its own Dockerfile, built from the repository root, e.g.
`docker build -f src/Services/Agency/Agency.Api/Dockerfile -t supadupa/agency-api .`

### 2c. Test UI (Angular)

`src/Frontend` is a small Angular app for testing the APIs by hand. It needs Node.js 22+ and the services running
(Docker Compose, or each API with `--launch-profile http`):

```bash
cd src/Frontend
npm install
npm start   # http://localhost:4200
```

The dev server proxies to the services' HTTP ports (5101/5102/5103). **Account → Seed demo data** creates a manufacturer
and an agency with sample data. The header switches between logged-in accounts, and a side panel logs every request and
response. See [src/Frontend/README.md](src/Frontend/README.md).

### 2d. Centralized logging, tracing and metrics

Every API logs with **Serilog** (console + OpenTelemetry sink) and emits **OpenTelemetry** traces (ASP.NET Core,
HttpClient, SQL) and metrics (ASP.NET Core, HttpClient, .NET runtime), set up once in `Shared.Web`
(`ObservabilityExtensions.cs`). Everything is exported over OTLP to a separate monitoring stack in `src/Observability`:
OpenTelemetry Collector → Elastic APM Server → Elasticsearch, viewed in Kibana.

```bash
cd src/Observability
cp .env.example .env      # set the passwords
docker compose up -d      # Kibana: http://localhost:5601 (user elastic)
```

The APIs send to `localhost:4317` under `dotnet run` and to `host.docker.internal:4317` from the API compose stack, and keep
working when the monitoring stack is down. The design and how to query logs, traces and metrics in Kibana are in
[src/Observability/README.md](src/Observability/README.md).

### 3. Database schema (Liquibase)

The schema lives in `src/Database` as Liquibase changelogs (formatted SQL), one per database. Liquibase is run by hand;
the frequently used commands are in [src/Database/README.md](src/Database/README.md).

| Changelog | Database(s) |
|-----------|-------------|
| `identity/changelog.yaml` | `SupaDupaIdentity` |
| `manufacturer/changelog.yaml` | `SupaDupaManufacturer` |
| `agency/changelog.yaml` | every Agency shard (`SupaDupaAgencyShard1`, `SupaDupaAgencyShard2`, ...) |

Each database has a Liquibase settings file in `src/Database` (`identity.properties`, `manufacturer.properties`,
`agency-shard1.properties`, ...) with its server, credentials and changelog, so applying the schema is
`liquibase --defaults-file=identity.properties update` run from that folder. When you add a shard, add a settings file
for it as well as an entry in `Sharding:Shards`.

To change the schema:

1. Add a new file such as `agency/changes/002-add-vin-to-transactions.sql` with one or more `--changeset` blocks (and
   `--rollback` statements), and include it at the end of that database's `changelog.yaml`. Never edit an applied changeset.
2. Make the same change to the EF Core model (entity + `OnModelCreating`), which is still the mapping the services use and
   the schema the integration tests create on SQLite.

Always run Liquibase from `src/Database`: it identifies changesets by the changelog path (e.g. `agency/changelog.yaml`).

The baseline changesets (`001-initial-schema.sql`) are skipped (marked as ran) for tables that already exist, so databases
created by the old EF Core migrations are adopted with their data. Their `__EFMigrationsHistory` table is dropped.

### 4. Tests

```bash
dotnet test SupaDupaDotNetBase.slnx
```

- `tests/Shared.Tests` – hash ring and messaging pipeline unit tests.
- `tests/Manufacturer.Application.Tests` – handler unit tests.
- `tests/IntegrationTests` – runs all three services in memory (`WebApplicationFactory`) on SQLite in-memory databases
  (two Agency shards, schema created from the EF model) and tests the full flows: auth, stock, buy requests, imports through real HTTP between services,
  sales, shard placement/isolation, and the Agency service working while the Manufacturer service is down.
- `tests/LoadTests` – k6 stress test against the Docker stack, with CPU/memory-limited APIs from
  `docker-compose.loadtest.yml`. See [tests/LoadTests/README.md](tests/LoadTests/README.md).

---

## Endpoints

| Service | Endpoint | Role |
|---------|----------|------|
| Identity | `POST api/auth/register`, `POST api/auth/login` | anonymous |
| Manufacturer | `POST api/manufacturers`, `GET api/manufacturers/me` | Manufacturer |
| Manufacturer | `GET/POST api/models`, `POST api/models/{id}/variants` | Manufacturer |
| Manufacturer | `GET/POST api/vehicles`, `PUT/DELETE api/vehicles/{id}` | Manufacturer |
| Manufacturer | `GET api/catalog` (variants with available stock, all manufacturers) | any |
| Manufacturer | `POST api/buy-requests` | Agency |
| Manufacturer | `GET api/buy-requests` (received) | Manufacturer |
| Agency | `POST api/agencies`, `GET api/agencies/me` | Agency |
| Agency | `POST api/imports` | Agency |
| Agency | `GET api/inventory`, `POST api/inventory/{id}/sell` | Agency |
| Agency | `GET/POST api/customers` | Agency |
| Agency | `GET api/transactions` | Agency |

---

## Features to Develop (TODO)

Search the solution for `// TODO` to find planned work:

| Location | TODO |
|----------|------|
| `Manufacturer.Application/Commands/CreateBuyRequestCommand.cs` | Let manufacturers **accept/reject** buy requests (currently auto-accepted when stock is sufficient). |
| `Agency.Domain/Models/CatalogCopies.cs` | **Sync** the Agency's copies of models/variants/vehicles with the Manufacturer service (events or a periodic job). |
| `Agency.Application/Commands/ImportVehiclesCommand.cs` | **Outbox / compensation** when the manufacturer accepted a buy request but saving the import locally fails. |
| Agency sharding | **Rebalance** data when shards are added or removed. |
| Repositories (catalog, inventory) | Extend name/VIN search to **full-text search**. |
| ~~`*.Api/Program.cs`~~ | ~~Configure **logging** (e.g. Serilog, OpenTelemetry) and export to external systems.~~ **Done:** Serilog + OpenTelemetry → Collector → Elastic APM → Elasticsearch/Kibana, see [src/Observability/README.md](src/Observability/README.md). |

---

## Not Implemented (Portability / Time)

To keep the project portable and quick to run, the following are **not** implemented:

- **Message broker** (e.g. RabbitMQ, Kafka) – services call each other synchronously over HTTP for now.
- **API gateway / service discovery** – clients call each service directly.
- **Full-text search**.

The services need only SQL Server and the API hosts (the monitoring stack in `src/Observability` is optional).

---

## Project structure

```
SupaDupaBase/
├── src/
│   ├── Shared/
│   │   ├── Shared.Application/     # CQRS interfaces, Messages, decorators, Result, ApiResponse, ICurrentUser
│   │   ├── Shared.Infrastructure/  # AuditableDbContext, EF repository base, consistent-hash sharding
│   │   └── Shared.Web/             # Hosting defaults: logging/telemetry, JWT, CORS, rate limiting, Swagger, middleware
│   ├── Services/
│   │   ├── Identity/      Identity.Api | .Application | .Domain | .Infrastructure
│   │   ├── Manufacturer/  Manufacturer.Api | .Application | .Domain | .Infrastructure
│   │   └── Agency/        Agency.Api | .Application | .Domain | .Infrastructure
│   ├── Database/          # Liquibase changelogs + one settings file per database
│   ├── Frontend/          # Angular test UI for the three APIs
│   └── Observability/     # Monitoring stack (own compose): OTel Collector, APM Server, Elasticsearch, Kibana
├── tests/
│   ├── Shared.Tests/
│   ├── Manufacturer.Application.Tests/
│   ├── IntegrationTests/
│   └── LoadTests/                 # k6 stress test
├── docker-compose.yml             # The three services (SQL Server and Liquibase are run separately)
├── docker-compose.loadtest.yml    # Load-test overrides: CPU/memory limits, rate limiting off
├── docker-compose.dcproj          # Visual Studio project to run/debug the compose stack (F5)
├── Directory.Build.props          # Shared project settings (net10.0, nullable, implicit usings)
└── SupaDupaDotNetBase.slnx
```

---

## License

See repository or solution root for license information.
