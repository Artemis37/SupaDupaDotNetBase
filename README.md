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
- Docker (to run the Liquibase schema migrations), or a local Liquibase 5 install with the SQL Server JDBC driver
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
| `RateLimiting` (`Enabled`, `GlobalPermitLimit`, `AuthPermitLimit`, ...) | all | Optional; defaults are on. |

The services don't create or migrate their databases. The schema is managed by Liquibase (see [3. Database schema](#3-database-schema-liquibase)),
so apply it before starting the services.

### 2. Run

Create the databases and apply the schema (here against a SQL Server on the host, port 1433):

```bash
docker build -t supadupa/db-migrations src/Database
docker run --rm -e DB_HOST=host.docker.internal -e DB_PASSWORD=Password@1 supadupa/db-migrations
```

Then start the three services (each in its own terminal), or use a multi-project start in Visual Studio / Rider:

```bash
dotnet run --project src/Services/Identity/Identity.Api --launch-profile https       # https://localhost:7101
dotnet run --project src/Services/Manufacturer/Manufacturer.Api --launch-profile https # https://localhost:7102
dotnet run --project src/Services/Agency/Agency.Api --launch-profile https           # https://localhost:7103
```

Swagger UI is available at `/swagger` in Development. Each API project has a `.http` file with the whole flow.

### 2b. Run with Docker Compose

`docker-compose.yml` starts SQL Server, runs the Liquibase migrations (`db-migrations`, which creates missing databases,
applies the changelogs and exits) and then the three services; no local SQL Server, .NET SDK or dev certificate is needed:

```bash
docker compose up --build -d
```

| Container | URL |
|-----------|-----|
| Identity | http://localhost:5101/swagger |
| Manufacturer | http://localhost:5102/swagger |
| Agency | http://localhost:5103/swagger |
| SQL Server | `localhost,14333` (user `sa`; port 14333 so it does not clash with a local SQL Server on 1433) |

Inside the compose network the services use plain HTTP (Agency calls `http://manufacturer:8080`). Settings come from
environment variables in the compose file; override `MSSQL_SA_PASSWORD`, `JWT_SECRET_KEY` or `ASPNETCORE_ENVIRONMENT`
from your shell or a `.env` file. Database files persist in the `sqlserver-data` volume (`docker compose down -v` removes them).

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

### 3. Database schema (Liquibase)

The schema lives in `src/Database` as Liquibase changelogs (formatted SQL), one per database:

| Changelog | Database(s) |
|-----------|-------------|
| `identity/changelog.yaml` | `SupaDupaIdentity` |
| `manufacturer/changelog.yaml` | `SupaDupaManufacturer` |
| `agency/changelog.yaml` | every Agency shard (`SupaDupaAgencyShard1`, `SupaDupaAgencyShard2`, ...) |

`src/Database/Dockerfile` builds Liquibase 5 plus the SQL Server JDBC driver and the changelogs. Its entry point,
`update.sh`, creates any missing database and runs `update` for each changelog. Settings are environment variables:
`DB_HOST`, `DB_PORT`, `DB_USER`, `DB_PASSWORD`, `IDENTITY_DB`, `MANUFACTURER_DB`, `AGENCY_SHARD_DBS` (space-separated),
`CREATE_DATABASES`, and `LIQUIBASE_COMMAND` (default `update`; e.g. `status --verbose` or `update-sql` to preview).
When you add a shard, add its database to `AGENCY_SHARD_DBS` as well as to `Sharding:Shards`.

To change the schema:

1. Add a new file such as `agency/changes/002-add-vin-to-transactions.sql` with one or more `--changeset` blocks (and
   `--rollback` statements), and include it at the end of that database's `changelog.yaml`. Never edit an applied changeset.
2. Make the same change to the EF Core model (entity + `OnModelCreating`), which is still the mapping the services use and
   the schema the integration tests create on SQLite.

If you run a local Liquibase install instead of the image, run it from `src/Database` and pass the changelog path relative
to that folder (e.g. `--changelog-file=agency/changelog.yaml`). Liquibase identifies changesets by that path.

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
| `*.Api/Program.cs` | Configure **logging** (e.g. Serilog, OpenTelemetry) and export to external systems. |

---

## Not Implemented (Portability / Time)

To keep the project portable and quick to run, the following are **not** implemented:

- **Message broker** (e.g. RabbitMQ, Kafka) – services call each other synchronously over HTTP for now.
- **API gateway / service discovery** – clients call each service directly.
- **External logging/query stack** (e.g. Elasticsearch).
- **Full-text search**.

The services need only SQL Server and the API hosts.

---

## Project structure

```
SupaDupaBase/
├── src/
│   ├── Shared/
│   │   ├── Shared.Application/     # CQRS interfaces, Messages, decorators, Result, ApiResponse, ICurrentUser
│   │   ├── Shared.Infrastructure/  # AuditableDbContext, EF repository base, consistent-hash sharding
│   │   └── Shared.Web/             # Hosting defaults: JWT, CORS, rate limiting, Swagger, middleware
│   ├── Services/
│   │   ├── Identity/      Identity.Api | .Application | .Domain | .Infrastructure
│   │   ├── Manufacturer/  Manufacturer.Api | .Application | .Domain | .Infrastructure
│   │   └── Agency/        Agency.Api | .Application | .Domain | .Infrastructure
│   ├── Database/          # Liquibase changelogs (identity, manufacturer, agency) + migrations image
│   └── Frontend/          # Angular test UI for the three APIs
├── tests/
│   ├── Shared.Tests/
│   ├── Manufacturer.Application.Tests/
│   └── IntegrationTests/
├── docker-compose.yml             # SQL Server + Liquibase migrations + the three services
├── docker-compose.dcproj          # Visual Studio project to run/debug the compose stack (F5)
├── Directory.Build.props          # Shared project settings (net10.0, nullable, implicit usings)
└── SupaDupaDotNetBase.slnx
```

---

## License

See repository or solution root for license information.
