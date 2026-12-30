# Capacity: which hardware to increase, and when

**Short answer:** on the measured machine, with the full seeded data set, **SQL Server CPU runs out first**. More API cores,
API memory or a faster disk would not raise throughput for the list endpoints. The main cause is how much data each
query reads, so fix the queries before buying database cores.

## How each resource relates to requests

| Resource | Relation to load | What running out looks like |
|---|---|---|
| CPU | Grows with requests/s × CPU time per request | Throughput stops growing. Extra concurrency only adds latency. |
| API memory | Grows with requests **in flight** and response size, not with requests/s directly | Garbage collection, then the container is killed |
| Database memory | Grows with the amount of **data the queries touch**, not with requests/s | Disk reads appear and the same query becomes many times slower |
| Disk reads | Grow only when the data is not in database memory | High read latency, page I/O waits |
| Disk writes | Grow with commits/s | Log write waits |

Three formulas:

```text
cores needed       = requests/s × CPU ms per request / 1000 / 0.7      (0.7 = rule-of-thumb target utilisation)
requests in flight = requests/s × latency in seconds
disk read MB/s     = requests/s × pages not in memory per request × 8 / 1024
```

## Which one to increase

Load the system, find the row that matches, change **one** thing, then measure again.

| What you see | Increase | Do not bother with |
|---|---|---|
| API container CPU at its limit, SQL Server CPU low | API CPU limit, or more API replicas | RAM, disk |
| SQL Server CPU near all cores, few disk reads | First reduce what the queries read. Then SQL Server cores. | API cores |
| SQL Server `PAGEIOLATCH_*` waits and data-file reads growing during steady load | SQL Server memory first, then disk read speed | API cores |
| `WRITELOG` waits growing, high log write latency | Disk write speed (put the log on a faster disk) | RAM |
| API container memory close to its limit | API memory limit | Disk |
| Latency high but nothing above is busy | Nothing yet: look for locks, the connection pool, or a slow Manufacturer call | All hardware |

How to look: start the [monitoring](../../src/Observability/README.md), run a load test under **Lab → Load tests**, open the dashboard
[Hardware use](http://localhost:15601/app/dashboards#/view/hardware-use) and set the start and end time of the load test.

- **Memory of a database server is always high.** SQL Server keeps all it can get. Too little shows as many disk reads.
- **Memory of an API near 100%:** Docker moves part of it to disk, which makes the API slow. The chart doesn't count that part.
- **Request steps kept or Log lines kept below 99%:** the monitoring is behind or lost some. CPU, memory and disk are still right.
- **Give Docker enough memory:** the monitoring takes up to 2.5 GB and the services up to 7 GB in load-test mode. With less, Docker
  moves memory to disk and every result gets worse.
- **Repeat a test before you compare.** The same test reached 135 and 166 requests per second with monitoring, 122 and 172 without
  (2026-12-28, target 1,000). So no cost of the monitoring is visible, and one run proves nothing.

The dashboard doesn't show what a database waits for. Query Store in SSMS does, per query, and these do for the whole server:

```sql
-- Totals since SQL Server started: run before and after a load test and compare.
SELECT wait_type, waiting_tasks_count, wait_time_ms
FROM sys.dm_os_wait_stats
WHERE wait_type LIKE 'PAGEIOLATCH%' OR wait_type IN ('WRITELOG', 'SOS_SCHEDULER_YIELD', 'RESOURCE_SEMAPHORE');

SELECT DB_NAME(database_id) AS db, file_id, num_of_reads, num_of_writes,
       io_stall_read_ms * 1.0 / NULLIF(num_of_reads, 0) AS avg_read_ms,
       io_stall_write_ms * 1.0 / NULLIF(num_of_writes, 0) AS avg_write_ms
FROM sys.dm_io_virtual_file_stats(NULL, NULL);
```

## The measured hardware

- The Docker VM has 8 CPUs and 7.65 GiB. SQL Server sees all 8 CPUs and targets 4.4–4.6 GB of memory.
- The load-test limits are 0.5 CPU / 256M for Identity and 1 CPU / 512M each for Manufacturer and Agency. SQL Server is not
  limited (`docker-compose.loadtest.yml:26-54` at commit `4999162`).
- The files of the four SupaDupa databases are on a Windows folder mounted into the container over 9p. tempdb is not.

## API CPU

| API CPU limit | Light read (`GET /api/agencies/me`, 32 clients) | Login (8 clients) |
|---|---|---|
| 0.5 | 157 requests/s | 35 logins in 25 s, p50 6.3 s |
| 1 | 340–412 requests/s | 7/s |
| 2 | 589–713 requests/s | 13/s |
| 4 | 892 requests/s | 29/s |

- The agency container used at least 90% of its limit in each sample, so its CPU was the bottleneck. At 4 CPUs the API, SQL Server and the
  load generator compete for the same 8 CPUs.
- From the 1 CPU rows, a light read costs about 2.4–2.9 ms of CPU and a login about 140 ms. Login is expensive because it
  verifies a BCrypt hash (`LoginQuery.cs:44`).
- Example: 1,000 light reads/s need 1000 × 2.9 / 1000 / 0.7 ≈ 4 cores. 10 logins/s need about 2 cores.
- **Login numbers are noisy.** A shorter 8 s series gave 2/s at 1 CPU and 9/s at 2 CPUs.

**More clients do not mean more throughput.** At 1 CPU, going from 4 to 256 clients kept throughput within 202–391 requests/s
while p50 latency rose from 8.7 ms to 581 ms.

## Database CPU

SQL CPU per request, largest seeded tenant, all data already in memory:

| Endpoint | SQL CPU per request |
|---|---|
| agency profile | under 1 ms |
| buy-requests | 155–176 ms |
| inventory | 306–344 ms |
| transactions | 394–399 ms |
| customers | 527–605 ms |
| vehicles | 1.3 s |
| models | 2.0–2.6 s |
| catalog | 4.4–6.2 s |

- `GET /api/inventory` served 18–23 requests/s with the API at 1 CPU **and** at 2 CPUs, while SQL Server used 552–660% CPU.
  Doubling API cores changed nothing.
- Running the same SQL directly in SQL Server gave 14.6–18.7 requests/s at every concurrency from 1 to 32. Average latency rose from
  57 ms to 1,855 ms.
- The SQL of a random mix of the 8 read endpoints ran 5.3–6.9 times per second for the largest tenants.
- For a tenant without rows, the same mix ran 12.7–23.8 times per second. Without the catalog query it ran more than
  13,000 times per second. These are SQL-only rates, not HTTP requests/s.

### Why the database is the limit

- The paged inventory, transactions, customers and vehicles queries count **all** matching rows before fetching one page
  (Agency `Repositories.cs:118`, `:165`, `:193`; Manufacturer `Repositories.cs:158`).
- One inventory request for the largest tenant reads about 302 MB from memory, as much as the whole `ImportedVehicles` table.
- The `(AgencyId, Status)` index does not contain `IsDeleted`, which the soft-delete filter adds to every query.
- Cached plans matter: inventory for a small tenant cost 805 page reads with its own plan and about 40,130 with the plan
  cached for the largest tenant.

## Database memory and disk reads

- The first `vehicles` request took 81 s and read 177,883 pages (1.4 GB) from disk. Runs 3 and 4, with the data in memory, took
  0.16–0.19 s.
- The data and indexes add up to about 5.8 GB, more than SQL Server's 4.4–4.6 GB target. No test exceeded the target, so a memory
  shortage is a **risk as the data grows**, not something observed.
- Reads from the Manufacturer data file averaged 41 ms. This is for a Windows folder mounted into a container, so it does not
  predict a native disk.

## API memory

- The agency container used 45 MiB idle and 81–129 MiB with 1 to 256 clients.
- Limits of 96 MiB, 128 MiB, 256 MiB and 1 GiB all gave 307–395 requests/s without failures. More API memory did not add throughput.
- This was measured with a very small response, and the 96 MiB run already used 87 MiB. Do not size down from it.

## Disk writes (not load-tested)

- Every commit waits for the transaction log: delayed durability is off in all four databases, and they use the FULL recovery model.
- Log writes averaged 1.35–2.96 ms, over at most a few hundred incidental writes per file. This says nothing about behaviour under
  write load.
- One import commits twice, in the Manufacturer database and in the agency's shard.

## Limits that are not hardware

- **Rate limiting (on by default):** each API process allows one client IP 100 requests per minute. Login is configured for 5 attempts
  per 15 minutes, but that limit does not take effect: in a test, 100 attempts passed before the first `429`. The likely cause is that
  the policy on `MapControllers` (`ServiceDefaultsExtensions.cs:135`) overrides the one on `AuthController.cs:16`.
- **Connection pool:** the repo sets no pool size, so the SQL client's default applies.

## Reading k6 results

`stress.js` creates new accounts, so its agency and manufacturer reads run for tenants without seeded rows. Only its catalog
read covers all manufacturers. A k6 result therefore looks better than what the largest tenants get, and is mostly decided by
the catalog query.

## How far to trust these numbers

- The load generator, the APIs, SQL Server and other containers shared one laptop. Most points are single runs of 7–25 s.
  At 1 CPU, 16 clients gave 202 requests/s and 32 clients gave 340–412. Trust the pattern, not the second digit.
- The SQL costs come from hand-written equivalents of the EF Core queries, and depend on the plan SQL Server picks.
- Telemetry export was off. With it on, expect a higher API cost per request.
- Not measured: writes, the Manufacturer API container, and the full k6 mix.
