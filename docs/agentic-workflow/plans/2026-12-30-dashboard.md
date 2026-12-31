---
doc-id: 2026-12-30-dashboard
status: ready
---

# Dashboard Implementation Plan

> Marked ready by Claude on the user's instruction. Carried out in one session, without an agent per task.

**Goal:** a dashboard before all other areas, with the leading agencies and manufacturers by sales and by stock.

**Architecture:** see `docs/agentic-workflow/tech-designs/2026-12-30-dashboard.md`.

**Tech Stack:** .NET 10, EF Core, NUnit; Angular 22, plain CSS, Node test runner.

## Global Constraints

- `NFR-dashboard-001` — No database schema change, so no new index either.
- `NFR-dashboard-002` — No automatic refresh, and another period doesn't read the stock again.
- `NFR-dashboard-003` — The simplest version. New problems go into `docs/technical/known-problems.md`, without the pattern that would solve them.
- `NFR-dashboard-004` — Usable at 375 px, in light and dark mode, and with the keyboard.
- No new npm or NuGet packages. Annotate each owned id in code and test: `// @BR-dashboard-NNN`, `// @ADR-dashboard-NNN`.

### Task 1: Period and ranking

**Files:** create `src/Shared/Shared.Application/Market/{SalesPeriod,MarketRanking}.cs`; test `tests/Shared.Tests/Market/{SalesPeriod,MarketRanking}Tests.cs`

**Owns:** `@BR-dashboard-005`, `@BR-dashboard-006`, `@BR-dashboard-007`, `@BR-dashboard-008`, `@BR-dashboard-009`, `@BR-dashboard-013` | `@ADR-dashboard-003`, `@ADR-dashboard-004`

- [x] Failing tests: December ends at the next 1 January; a year; all time; current month allowed; next month, month 13, year 0 and month without year refused; totals over 8 companies with 5 listed; ties by value, then name; stock ties by name; nothing sold gives zeros and an empty list
- [x] Implement, tests pass, commit `feat(shared): sales periods and company rankings`

### Task 2: Manufacturer figures

**Files:** create `IMarketRepository`, `MarketRepository`, `Queries/MarketQueries.cs`, `Controllers/MarketController.cs`; modify the service registration; test `tests/IntegrationTests/MarketTests.cs`

**Owns:** `@BR-dashboard-001`, `@BR-dashboard-004`, `@BR-dashboard-010`, `@BR-dashboard-012` | `@ADR-dashboard-005`

- [x] Failing tests: 3 vehicles in one request count as 3 with their old price after a price change; sold and deleted vehicles aren't stock; manufacturer, agency and admin get the same answer; no login → 401; a sale outside the period isn't counted; a future month → 400; only the agreed fields are in the answer
- [x] Implement, tests pass, commit `feat(manufacturer): sales and stock per manufacturer`

### Task 3: Agency figures

**Files:** the same set in Agency; the repository uses `AgencyDbContextFactory` and `IShardResolver.AllShards`

**Owns:** `@BR-dashboard-003`, `@BR-dashboard-011` | `@ADR-dashboard-002`

- [x] Failing tests: agencies on both shards are in one ranking and one total; the same answer for every role, also for an agency without a profile; a failed order isn't a sale, and its reserved vehicle isn't stock; a broken shard → 500 without figures
- [x] Implement, tests pass, commit `feat(agency): sales and stock per agency`

### Task 4: [UI] Dashboard

**Files:** create `pages/dashboard/{routes,dashboard,figures,period,loaded}.ts` with specs for the last two; modify `core/{accounts,session.service,api.service,models}.ts`, `shared/sign-in.ts`, `app.{ts,routes.ts}`, `styles.css`

**Owns:** `@BR-dashboard-002` | `@ADR-dashboard-001`, `@ADR-dashboard-006`, `@ADR-dashboard-007`

- [x] Failing Node tests: the first valid login of any role, skipping expired ones; this year has no months after the current one; a chosen month that doesn't exist in the new year is dropped; a late answer to an older request is ignored; a failure leaves no old figures
- [x] Implement, `npm test` and `npx ng build` pass, commit `feat(frontend): dashboard`

### Task 5: Documents and check

- [x] READMEs, `.http` files, known problems
- [x] Check in the browser: 1280 and 375 px, light and dark, a service stopped, no login
- [x] Review the whole change
- [x] Merge into `migrate-to-independant-services`
