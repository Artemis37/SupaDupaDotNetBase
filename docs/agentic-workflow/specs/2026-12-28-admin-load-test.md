---
doc-id: 2026-12-28-admin-load-test
status: ready
source-doc: N/A (requested in chat)
---

# Spec: Load tests from the admin portal

## 1. Problem & Why

The goal of this project is to see how the number of requests relates to hardware. Today that takes several terminal steps: restart both stacks with other settings, run a load test program that isn't installed on this computer, and read the results from log files. The admin portal should do all of it.

This is part 1 of 2. Part 2 shows CPU, memory and disk use per API and database server in Kibana, and gets its own spec.

Rules marked _(suggested)_ were proposed during discovery and accepted by the user with this spec. The others are the user's own choices.

## 2. User Stories

| ID | User Story | Related BRs |
|----|------------|-------------|
| US-01 | As the admin, I want to prepare the system for a load test without a terminal, so that I can start testing quickly | BR-admin-load-test-001, BR-admin-load-test-002, BR-admin-load-test-003, BR-admin-load-test-004 |
| US-02 | As the admin, I want to change hardware limits, so that I can compare, for example, 1 CPU with 2 CPUs | BR-admin-load-test-005, BR-admin-load-test-006, BR-admin-load-test-007, BR-admin-load-test-008, BR-admin-load-test-009, BR-admin-load-test-010 |
| US-03 | As the admin, I want to run, watch and stop a load test, so that I can see how many requests per second the APIs handle | BR-admin-load-test-011, BR-admin-load-test-012, BR-admin-load-test-013, BR-admin-load-test-014, BR-admin-load-test-015, BR-admin-load-test-016, BR-admin-load-test-017, BR-admin-load-test-018, BR-admin-load-test-019, BR-admin-load-test-020, BR-admin-load-test-021, BR-admin-load-test-028 |
| US-04 | As the admin, I want to keep the results, so that I can relate them to the hardware limits I used | BR-admin-load-test-022, BR-admin-load-test-023, BR-admin-load-test-024, BR-admin-load-test-025, BR-admin-load-test-026, BR-admin-load-test-027 |

## 3. Business Rules

All rules are new.

### Who can use it

- `BR-admin-load-test-001` — Only the admin can see or control load tests and load-test mode. _(suggested)_
  - ✅ The admin starts a load test → it starts
  - ❌ An agency account tries to start one → refused, and no accounts or data are created

### Load-test mode

- `BR-admin-load-test-002` — The admin can turn load-test mode on and off without using a terminal.
  - ✅ The admin turns it on → the APIs restart, and load tests can be started
  - ❌ One API doesn't come back after the restart → the admin is told which one, and load-test mode doesn't count as on
- `BR-admin-load-test-003` — Load-test mode stays on until the admin turns it off.
  - ✅ Two load tests in a row → no restart between them
- `BR-admin-load-test-004` — While load-test mode is on, the APIs don't limit how many requests one caller may send.
  - ✅ 500 requests per second from one caller → none are refused for being too many
  - ❌ Load-test mode is off → the normal limit applies again

### Hardware limits

- `BR-admin-load-test-005` — While load-test mode is on, the admin can set the CPU and memory limit of each API and each database server.
  - ✅ Agency goes from 1 to 2 CPUs → the next load test runs with 2 CPUs
- `BR-admin-load-test-006` — A hardware limit can't exceed the CPUs and memory available to Docker on this computer. _(suggested)_
  - ✅ 4 CPUs on a computer with 8 → accepted
  - ❌ 16 CPUs on a computer with 8 → refused, with the highest allowed value, and nothing restarts
- `BR-admin-load-test-007` — A database server's memory limit is at least 2 GB.
  - ✅ 2 GB → accepted
  - ❌ 1 GB → refused, and nothing restarts
- `BR-admin-load-test-008` — Turning load-test mode on always starts from the default hardware limits. _(suggested)_
  - ✅ Agency was set to 2 CPUs yesterday, and load-test mode was turned off since → Agency starts at its default of 1 CPU
- `BR-admin-load-test-009` — When load-test mode is turned off, every API and database server returns to its normal hardware limits. _(suggested)_
  - ✅ A database server had 4 CPUs in load-test mode → it goes back to its normal 2 CPUs
- `BR-admin-load-test-010` — Load-test mode and hardware limits can't change while a load test is running. _(suggested)_
  - ✅ The load test has ended → limits can change
  - ❌ The admin turns load-test mode off during a load test → refused, and the load test continues

### Starting a load test

- `BR-admin-load-test-011` — A load test starts only while load-test mode is on.
  - ✅ Load-test mode is on → it starts
  - ❌ Load-test mode is off → refused with the reason, and no accounts are created
- `BR-admin-load-test-012` — A load test starts only when Identity, Manufacturer and Agency all answer. _(suggested)_
  - ✅ All three answer → it starts
  - ❌ Manufacturer is down → refused, naming Manufacturer
- `BR-admin-load-test-013` — The target rate of a load test is a whole number from 1 to 1,000 requests per second. _(suggested)_
  - ✅ 100 requests per second → accepted
  - ❌ 0 or 1,001 → refused, with the allowed range
- `BR-admin-load-test-014` — The duration of a load test is a whole number from 1 to 60 minutes. _(suggested)_
  - ✅ 5 minutes → accepted
  - ❌ 0 or 61 minutes → refused, with the allowed range
- `BR-admin-load-test-015` — Only one load test runs at a time. _(suggested)_
  - ✅ The previous load test has ended, for any reason → a new one starts
  - ❌ Two starts at the same moment → exactly one runs, and the other is refused
- `BR-admin-load-test-016` — A load test sends requests to Identity, Manufacturer and Agency only. _(suggested)_
  - ✅ A load test runs → Sales and Payment receive no requests from it

### While it runs

- `BR-admin-load-test-017` — During a load test, the admin can see the time elapsed, target rate, reached rate, requests sent, failed requests and dropped requests.
  - ✅ Target 200 per second, the APIs manage 140 → both numbers are visible while it runs
- `BR-admin-load-test-018` — The admin can stop a running load test at any time and keep its results so far.
  - ✅ Stopped after 3 of 10 minutes → recorded as Stopped, with 3 minutes of results
  - ❌ Stopped just after it ended by itself → it stays Completed
- `BR-admin-load-test-019` — A load test continues when the admin leaves or the admin's login expires. _(suggested)_
  - ✅ The admin leaves and logs in again 10 minutes later → the same load test is still running, with current numbers
- `BR-admin-load-test-020` — A load test continues for its full duration when an API or database server stops working.
  - ✅ Agency goes down in minute 2 of 5 → the load test ends at minute 5 and shows the failed requests
- `BR-admin-load-test-021` — The scheduled vehicle sync keeps its schedule during a load test.
  - ✅ A sync is due in minute 3 of a load test → it runs

### Results

- `BR-admin-load-test-022` — A load test that reaches its full duration is recorded as Completed, however slow the APIs were. _(suggested)_
  - ✅ Most requests took longer than a second → Completed
- `BR-admin-load-test-023` — A load test whose load generator stops unexpectedly is recorded as Failed. _(suggested)_
  - ✅ The load generator crashes in minute 2 → Failed, with the reason
  - ❌ The computer restarts during a load test → it is not left as running
- `BR-admin-load-test-024` — The result of a load test shows its target rate, reached rate, requests sent, response times per kind of request, and the hardware limits it ran with. _(suggested)_
  - ✅ Agency had 2 CPUs → the result says 2 CPUs, also after the limit changes later
  - ❌ No request was answered → the result says so instead of showing a response time of 0
- `BR-admin-load-test-025` — The result of a load test counts failed requests and dropped requests separately. _(suggested)_
  - ✅ 40 requests got errors and 200 were never sent → 40 failed, 200 dropped
- `BR-admin-load-test-026` — The result of a load test says whether a vehicle sync ran during it.
  - ✅ A sync overlapped the load test → the result says so
- `BR-admin-load-test-027` — The results of the latest 10 load tests are kept. _(suggested)_
  - ✅ An 11th load test ends → the oldest result is gone

### Replacing the terminal

- `BR-admin-load-test-028` — The terminal command for fixed-rate load tests is retired. _(suggested)_
  - ✅ Someone reads the project's instructions → they describe only the admin's way to run a fixed-rate load test

## 4. Design Requirements / NFR + Compliance/Security

- `NFR-admin-load-test-001` (Security) — Whatever restarts the containers performs only these actions: turn load-test mode on, turn it off, and set the listed hardware limits. It accepts them only from the admin, and only from this computer.
- `NFR-admin-load-test-002` (Responsiveness) — Numbers of a running load test are at most 5 seconds old, and stopping it ends new requests within 10 seconds.
- `NFR-admin-load-test-003` (Reliability) — A load generator that stops unexpectedly is noticed within 30 seconds.
- `NFR-admin-load-test-004` (Accuracy) — The accounts a load test uses stay logged in for its whole duration, so no request fails because of an expired login.
- `NFR-admin-load-test-005` (Accuracy) — The load generator uses at most 1 CPU, because it shares the computer with the APIs it measures.
- `NFR-admin-load-test-006` (Independence) — Load tests work when Kibana isn't running.

## 5. Out of Scope

- Showing hardware use (part 2, in Kibana)
- Load that climbs to a peak; load on Sync, Sales or Payment; changing the mix of requests
- Comparing results side by side, charts, exports and scheduled load tests
- Removing the accounts, vehicles and sales a load test creates. They stay, so the databases grow and later load tests may be slower.
- Load from another computer

## 6. Open Questions

| # | Question | Type | Blocking? | Owner | Resolution |
|---|----------|------|-----------|-------|------------|
| OQ-01 | Turning load-test mode on or off also restarts Sync. A sync in progress then stays "Running", and a stopped schedule turns itself back on (known problems 15 and 16). Accept this for now? | Business | ❌ | User | Accepted by the user on 2026-12-28. Both problems stay on the list to fix later. |

## 7. Dependencies

| Dependency | Type | Status |
|------------|------|--------|
| k6, the load test program | software | pending: not on this computer, needs one download that the user approves |
| The two Docker stacks, the admin login and the admin portal | feature | available, but not committed to git yet |
