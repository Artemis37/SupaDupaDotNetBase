# SupaDupaBase

**A wizard for learning system design by trying it out.** It is a small car-trading platform made of real services and real
databases. You limit its hardware, send it traffic, watch what breaks, apply a design pattern, and measure what changed.

I'm building it to test the theory of design patterns in practice. The services start out simple, with their
[problems written down](docs/technical/known-problems.md), so that I can see a problem happen first, and then see what a pattern really
does for the service.

It is also meant to grow a sense of how much hardware a service needs. The CPU and memory of each service can be limited, and a load test
sends a fixed number of requests per second. That shows how the two relate, and which part runs out first. The hardware stays small on
purpose: the goal is to handle more load with better design, not with a bigger machine.

---

## Requests and hardware

Three formulas turn a number of requests into hardware:

```text
CPU cores needed   = requests per second × CPU ms per request / 1000 / 0.7     (0.7 = keep 30% free)
requests in flight = requests per second × response time in seconds
disk read MB/s     = requests per second × pages not in memory per request × 8 / 1024
```

What one request costs matters more than how many there are. These costs were measured in this project:

| Request | CPU per request | Cores for 20 requests/s | Cores for 1,000 requests/s |
|---|---|---|---|
| Read one profile | about 3 ms in the API | 0.1 | 4 |
| Log in (checks a password hash) | about 140 ms in the API | 4 | 200 |
| List the inventory of a very large agency | about 340 ms in the database | 10 | 490 |

The cores are calculated with the first formula. The costs come from one laptop, so learn the proportions, not the exact numbers.

**What runs out first?**

| What you see | What it means |
|---|---|
| CPU of the API at its limit, database quiet | The API needs more CPU, or more copies of itself |
| CPU of the database at its limit | The queries read too much. Fix those before adding cores |
| Many disk reads | The data doesn't fit in the memory of the database |
| Slow, but nothing is busy | Requests wait for something else: locks, database connections or another service |

All measurements, and how to read them: [docs/technical/capacity.md](docs/technical/capacity.md).

---

## The fictional business

Manufacturers build cars. Agencies buy them in bulk and sell them to customers.

```mermaid
flowchart LR
    M["Manufacturer<br/>builds vehicles"] -->|"sells stock to"| A["Agency<br/>keeps an inventory"]
    A -->|"sells a vehicle to"| C["Customer<br/>pays"]
```

1. A manufacturer adds its **models**, their **variants** (each with a price) and the **vehicles** in stock.
2. An agency browses the catalog of all manufacturers and **imports** a number of vehicles. The manufacturer checks its stock and
   marks them as sold.
3. The agency stores **its own copy** of those vehicles. So its inventory, customers and sales keep working while the Manufacturer
   service is down. Only importing stops.
4. The agency **sells** a vehicle to a customer. This is the most interesting flow, because three services must agree:

```mermaid
sequenceDiagram
    actor Agent as Agency employee
    participant Sales
    participant Agency
    participant Payment
    Agent->>Sales: Sell this vehicle to this customer
    Sales->>Agency: Reserve the vehicle
    Sales->>Payment: Charge the customer
    Sales->>Agency: Mark the vehicle as sold
    Sales-->>Agent: Order completed
```

What if Payment answers too late, or Agency stops just after the charge? Try it in the Lab, and compare what each service recorded.

---

## High-level design

```mermaid
flowchart TB
    UI["Test UI"]
    LoadTest["LoadTest"]

    subgraph S2["Agency stack"]
        Sales -->|"reserve, sell"| Agency
        Sales -->|"charge"| Payment
        Sync
        Agency --> Ring{{"hash ring by agency"}}
        Ring --> Shard1[("Shard 1")]
        Ring --> Shard2[("Shard 2")]
    end

    subgraph S1["Manufacturer stack"]
        Manufacturer
        Identity["Identity<br/>(login)"]
    end

    UI --> S2 & S1
    LoadTest -.->|"requests, limits"| S2 & S1
    Agency -->|"buy vehicles"| Manufacturer
    Sync -->|"copy all vehicles"| Manufacturer
```

- The Manufacturer and Agency stacks act like two separate servers. Each has its own SQL Server, with its own CPU and memory limit.
- Every service except LoadTest has its own database. Only the one of Agency is split into shards, so only that one is drawn.
- The services call each other directly over HTTP. A login gives a token (JWT) that all services accept.

### Services

| Service | Responsibility | Database | URL |
|---------|----------------|----------|-----|
| **Identity** | Accounts and login | One database | http://localhost:5101 |
| **Manufacturer** | Models, variants, vehicle stock, catalog, and the purchases by agencies | One database | http://localhost:5102 |
| **Agency** | Importing vehicles, inventory, customers and transactions | Sharded | http://localhost:5103 |
| **Sync** | Copies the vehicles of all manufacturers, on request and every 5 minutes. No other service uses the copy yet | One database | http://localhost:5104 |
| **Sales** | Orders: reserve the vehicle, charge the customer, mark it as sold | One database | http://localhost:5105 |
| **Payment** | A fake payment provider that can approve, decline, answer slowly or not in time | One database | http://localhost:5106 |
| **LoadTest** | Runs the load tests of the Lab and sets the hardware limits | None (files) | http://127.0.0.1:5107 |

Identity, Manufacturer and Agency follow Clean Architecture. Sync, Sales and Payment are one small project each, without any
resilience or consistency pattern yet, so that you can see why such patterns exist.

### Agency sharding (consistent hashing)

There is no lookup table that says where an agency lives. Each shard is placed on a hash ring many times (virtual nodes). The id of an
agency is hashed onto the ring, and the agency lives on the first shard found walking clockwise
([ConsistentHashRing.cs](src/Shared/Shared.Infrastructure/Sharding/ConsistentHashRing.cs)).

- Adding a shard moves only about 1/N of the agencies instead of nearly all of them. Moving their data is not automated yet.
- The **name** of a shard is what is hashed, so never rename a shard that holds data.
- Figures about all agencies, such as the dashboard, have to read every shard.

---

## Features

| Feature | What you can do with it | Where |
|---------|-------------------------|-------|
| **Demo data** | Make a manufacturer and an agency with one click, and add up to 10,000 mock vehicles at a time | Lab → Main control |
| **Large data set** | Fill the databases with millions of unevenly spread rows, to see slow queries | [Seeder](src/Database/Seeder/README.md) |
| **Load tests** | Send 1 to 1,000 requests per second for up to an hour. See the reached rate, failed and dropped requests, and response times (p95, p99). The latest 10 results are kept | Lab → Load tests |
| **Hardware limits** | Set the CPU and memory of each service and database | Lab → Load tests |
| **Payment failures** | Let the payment provider decline, answer after 5 seconds, or charge without answering in time | Lab → Sync and payments |
| **Sale across services** | Sell a vehicle and compare what Sales and Payment each recorded | Lab → Sale across services |
| **Vehicle sync** | Run, schedule or stop a large copy job between two services | Lab → Sync and payments |
| **Monitoring** | Follow one request through all services and queries, and see CPU, memory, disk and response time per service | [Kibana](src/Observability/README.md) |
| **Known problems** | A list of what can go wrong, each with how to see it | [known-problems.md](docs/technical/known-problems.md) |
| **Business screens** | Work as a manufacturer or an agency, and see the best sellers on the dashboard | Test UI |
| **Wipe** | Empty all databases and start again | Lab → Main control |

---

## Patterns Used

| Pattern | Where |
|--------|--------|
| **Microservices** | Separate web APIs with their own databases; they talk over HTTP. |
| **Clean Architecture** | `*.Api`, `*.Application`, `*.Domain`, `*.Infrastructure` in Identity, Manufacturer and Agency; dependencies point inward to Domain. |
| **CQRS** | Commands (write) and Queries (read) with separate handlers; dispatch via `Messages`. See [README-DECORATORS.md](README-DECORATORS.md). |
| **Decorators** | `[Logging]`, `[Validation]`, `[Audit]` around command/query handlers. |
| **Repository / Unit of Work** | Repositories per aggregate over one DbContext per request. |
| **Result** | Handlers return `Result` / `Result<T>` instead of throwing for business failures. |
| **Consistent-hash sharding** | Agency databases, keyed by agency id. |
| **Soft delete + audit columns** | `AuditableDbContext` for every `IAuditEntity`. |
| **Optimistic concurrency** | Vehicles (manufacturer) and imported vehicles (agency) cannot be sold twice concurrently. |
| **API response wrapper** | All endpoints return `ApiResponse<T>` (Success, Message, Data, ErrorCode, Timestamp, ValidationErrors). |

---

## Setup

You need **Docker Desktop**, **Liquibase 5** with its SQL Server driver, and **Node.js 22.18+**. Run the commands in PowerShell, from the
root of the repository.

**1. Create the databases** (only the first time, details in [src/Database](src/Database/README.md))

```powershell
docker compose -f docker/manufacturer/docker-compose.yml up -d sql-manufacturer
docker compose -f docker/agency/docker-compose.yml up -d sql-agency
.\src\Database\setup-databases.ps1
```

**2. Start the services**

```powershell
docker compose -f docker/manufacturer/docker-compose.yml up --build -d
docker compose -f docker/agency/docker-compose.yml up --build -d
```

**3. Start the load tests** (optional)

```powershell
docker pull grafana/k6:2.4.0
docker compose -f docker/loadtest/docker-compose.yml up --build -d
```

**4. Start the monitoring** (optional, but you need it to see the hardware use): [src/Observability](src/Observability/README.md)

**5. Start the test UI** (details in [src/Frontend](src/Frontend/README.md))

```powershell
cd src/Frontend
npm install
npm start
```

Open http://localhost:4200, go to **Lab → Main control** (the Lab password is `Password@1`) and press **Make demo data**. Load tests,
mock vehicles and payment settings need an admin login. Add one under **Admin accounts** on the same page, or use the one set in
[docker/manufacturer/docker-compose.yml](docker/manufacturer/docker-compose.yml).

The settings you can change are listed at the top of each compose file. Everything about databases, the UI, logging and load tests is
in its own guide:

| Guide | About |
|-------|-------|
| [src/Database](src/Database/README.md) | Creating and changing the schema, adding a shard |
| [src/Database/Seeder](src/Database/Seeder/README.md) | Filling the databases with millions of rows |
| [src/Frontend](src/Frontend/README.md) | The test UI and every section of the Lab |
| [src/Observability](src/Observability/README.md) | Logs, traces, metrics and the hardware dashboard |
| [tests/LoadTests](tests/LoadTests/README.md) | What a load test sends, and how to read the results |

---

## What comes next

New features will be built from the [known problems](docs/technical/known-problems.md): each one is a problem the services have today, and a
suggestion for what to build next.

---

## Project structure

```
SupaDupaBase/
├── src/
│   ├── Shared/            # Used by all services: CQRS pipeline, sharding, login, logging, rate limiting
│   ├── Services/          # Identity, Manufacturer, Agency, Sync, Sales, Payment, LoadTest
│   ├── Database/          # Database schema (Liquibase) and the seeder
│   ├── Frontend/          # Test UI (Angular): Dashboard, Manufacturer, Agency and Lab
│   └── Observability/     # Monitoring: OpenTelemetry Collector, APM Server, Elasticsearch, Kibana
├── docker/                # One stack per folder, with normal and load-test settings
│   ├── manufacturer/      # Identity, Manufacturer and their SQL Server
│   ├── agency/            # Agency, Sync, Sales, Payment and their SQL Server
│   └── loadtest/          # LoadTest, which controls the other two
├── tests/                 # Unit and integration tests, and the k6 load test scripts
└── docs/technical/        # Capacity measurements and known problems
```

---

## License

See repository or solution root for license information.
