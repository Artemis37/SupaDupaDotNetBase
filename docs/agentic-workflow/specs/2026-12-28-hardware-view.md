---
doc-id: 2026-12-28-hardware-view
status: ready
---

# Spec: Hardware use in Kibana

## 1. Problem & Why

The services run on a fixed amount of CPU and memory. The goal is to see how they behave with only that hardware, and later to handle more load by applying design patterns instead of adding hardware.

A load test shows how many requests per second the services reach, but not what the hardware was doing. In the first test at 1,000 requests per second, CPU was the limit for about 15 seconds. After that the rate kept falling while the CPU had room. Finding that out took reading numbers from a terminal during the test.

This is part 2 of 2. Part 1 runs the load tests from the admin portal (`2026-12-28-admin-load-test`).

Rules marked _(suggested)_ were proposed during discovery. The others are the user's own choices.

## 2. User Stories

| ID | User Story | Related BRs |
|----|------------|-------------|
| US-01 | As the developer, I want to see CPU, memory, disk and response time during a load test, so that I know what the services ran into | BR-hardware-view-001, BR-hardware-view-002, BR-hardware-view-003, BR-hardware-view-004, BR-hardware-view-005, BR-hardware-view-006, BR-hardware-view-007, BR-hardware-view-008 |
| US-02 | As the developer, I want to trust what I see, so that I don't draw the wrong conclusion | BR-hardware-view-009, BR-hardware-view-010, BR-hardware-view-011, BR-hardware-view-012, BR-hardware-view-013 |
| US-03 | As the developer, I want this project's monitoring next to my other project's, so that I don't have to give one up | BR-hardware-view-014, BR-hardware-view-015, BR-hardware-view-016, BR-hardware-view-017 |

## 3. Business Rules

### What Kibana shows

- `BR-hardware-view-001` — Kibana shows how much CPU each service used over time.
  - ✅ Agency used 0.95 CPU for 15 seconds, then 0.4 → both are visible
- `BR-hardware-view-002` — Kibana shows for how long a hardware limit held a service's CPU back. _(suggested)_
  - ✅ Agency wanted more than its 1 CPU for 15 seconds → those 15 seconds stand out
  - ❌ Agency was busy but stayed under its limit → no time held back
- `BR-hardware-view-003` — Kibana shows how much memory each service used over time, without the files the system keeps in spare memory. _(suggested: without those files)_
  - ✅ Manufacturer grows from 80 to 275 MB during a test → visible
  - ❌ A database server fills its memory up to its limit → shown as it is. SQL Server always does this, and the explanation next to the numbers says so
- `BR-hardware-view-004` — Kibana shows how much each service read from and wrote to disk over time.
  - ✅ The data no longer fits in a database server's memory → its disk reads rise
  - ❌ A percentage of the disk → not shown, because all services share one disk without a limit
- `BR-hardware-view-005` — Kibana shows the response time of each API over time, as p95 and p99 like in a load test's result. _(suggested: p95 and p99)_
  - ✅ Response times climb from 50 ms to 9 seconds during a test → visible per API
  - ❌ An API got no requests → no response time, not 0
- `BR-hardware-view-006` — The services shown are the six APIs, both database servers, the load generator, and the monitoring itself.
  - ✅ The monitoring takes 2 CPUs during a load test → visible next to the APIs
  - ❌ Containers of other projects → not shown
- `BR-hardware-view-007` — CPU and memory are shown together with the hardware limit that applied at that moment.
  - ✅ One test with Agency at 1 CPU, the next at 2 → each period shows its own limit
  - ❌ No limit, as for the APIs outside load-test mode → only the amount used, no percentage
- `BR-hardware-view-008` — CPU, memory, disk and response time can be read together for one chosen period.
  - ✅ The start and end of a load test are chosen → all four show exactly that period
  - ✅ Two tests 30 seconds apart → each can be looked at alone

### Whether the numbers can be trusted

- `BR-hardware-view-009` — There is a measurement at least every 5 seconds. _(suggested)_
  - ✅ A 1-minute test → at least 12 measurements per service
  - ❌ One measurement a minute, as the APIs send today → not enough: a 15-second peak disappears
- `BR-hardware-view-010` — A service stays the same service in Kibana when its container is replaced. _(suggested)_
  - ✅ Load-test mode is turned on, which replaces the containers → Agency's history continues
  - ❌ Its counters start again at zero → no negative number and no false peak
- `BR-hardware-view-011` — A period without measurements looks empty. _(suggested)_
  - ✅ Agency crashes for 20 seconds → 20 seconds without numbers, not 0
  - ✅ The monitoring starts halfway through a load test → numbers from then on
- `BR-hardware-view-012` — In load-test mode, the request details of every request are kept, as they are outside it.
  - ✅ One import took 55 seconds during a load test → its steps can be looked up afterwards
- `BR-hardware-view-013` — When the monitoring can't keep up, it loses request details before it loses CPU, memory and disk numbers. _(suggested)_
  - ✅ 1,000 requests per second for a minute → the CPU, memory and disk numbers are complete
  - ❌ Request details are missing → the developer can see that some were lost

### Next to the other project

- `BR-hardware-view-014` — This project's monitoring and the other project's monitoring can run at the same time.
  - ✅ The other project's monitoring is running → this one starts, and the other keeps running unchanged
- `BR-hardware-view-015` — The services of this project send their data only to this project's monitoring.
  - ✅ Both are running → a request to Agency appears in this project's Kibana
  - ❌ Only the other project's monitoring is running → it receives nothing from this project. Today it does
- `BR-hardware-view-016` — The instructions say how much free memory Docker needs for a load test with monitoring, and which containers can be stopped to get it. _(suggested)_
  - ✅ Too little is free → the developer stops the other project's containers by hand, and starts them again later
  - ❌ Something is stopped automatically → never
- `BR-hardware-view-017` — Monitoring data is removed after 7 days. _(suggested)_
  - ✅ A load test of yesterday → still visible
  - ❌ A load test of 8 days ago → its numbers are gone; its result in the admin portal stays

## 4. Design Requirements / NFR

- `NFR-hardware-view-001` (Independence) — Starting, stopping or losing the monitoring never restarts or stops a service or a load test.
- `NFR-hardware-view-002` (Hardware) — The hardware limits of the services stay as they are. The monitoring gets its own: at most 2 CPUs and 2.5 GB of memory. _(suggested)_
- `NFR-hardware-view-003` (Accuracy) — The same load test is run once with and once without monitoring, and the difference in reached rate is written down.
- `NFR-hardware-view-004` (Freshness) — A measurement is visible in Kibana within 30 seconds. _(suggested)_
- `NFR-hardware-view-005` (Security) — The monitoring is reachable from this computer only, and asks for a login.
- `NFR-hardware-view-006` (Setup) — After the first start, everything this spec shows is there without building it by hand. _(suggested)_

## 5. Out of Scope

- Finding slow or blocking queries: done with Query Store in SSMS. It is already on in all seven databases
- The reached rate over time, and a link from the Lab page to Kibana
- Advice on what to do, warnings, and comparing two load tests side by side
- Adding hardware or raising limits
- Applying design patterns: comes later, one problem at a time
- Changing the other project's monitoring

## 6. Open Questions

| # | Question | Type | Blocking? | Owner | Resolution |
|---|----------|------|-----------|-------|------------|
| OQ-01 | Which monitoring? | Business | ✅ | User | This project's own, on other ports, next to the other one |
| OQ-02 | Keep the details of every request in load-test mode? | Business | ✅ | User | Yes, all of them |
| OQ-03 | Can the monitoring store the details of 1,000 requests per second within its own hardware limit? | Technical | ❌ | Tech-design | (open) Measured while building. If not, the user decides between fewer details and a higher limit for the monitoring |

## 7. Dependencies

| Dependency | Type | Status |
|------------|------|--------|
| Images for Elasticsearch, Kibana and the rest, several GB | infra | Not downloaded. The user is asked first |
| Free memory in Docker. It has 7.8 GB, and about 2.2 GB is free while both projects run | infra | Too little for a load test with monitoring: the other project's containers (about 2.6 GB) have to be stopped for it |
