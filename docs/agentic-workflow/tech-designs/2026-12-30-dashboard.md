---
doc-id: 2026-12-30-dashboard
status: ready
---

# Technical Design: Dashboard

Spec: `docs/agentic-workflow/specs/2026-12-30-dashboard.md`. Marked ready by Claude on the user's instruction.

## 1. Overview

Manufacturer and Agency each get two read calls: sales in a period, and stock now. The browser calls both services and shows the four answers next to each other. No new service, no schema change.

## 2. Context & High-Level Architecture

```mermaid
flowchart LR
    D["Dashboard<br/>(any valid login)"]
    D -- "sales, stock" --> MS["Manufacturer"] --> MD[("Manufacturer DB")]
    D -- "sales, stock" --> AS["Agency"]
    AS --> S1[("Shard 1")]
    AS --> S2[("Shard 2")]
```

## 3. Proposed Solution

### Architecture decisions

- `ADR-dashboard-001`: the browser asks both services itself
  - Why: the two sides must be able to fail separately, and a service in between would only pass the answers on. Accepted: four calls each time the dashboard opens.
- `ADR-dashboard-002`: Agency reads every shard, one after the other, with the per-agency filter turned off for these reads only
  - Why: the normal context sees one agency on one shard, so a manufacturer would silently get zeros. A failing shard fails the whole call, which is what the spec asks for. Accepted: the soft-delete rule has to be repeated in these queries, and all agency figures depend on every shard.
- `ADR-dashboard-003`: the database groups per company, and the service makes the ranking and the total from those groups
  - Why: one scan gives both, so they always agree, and the groups of all shards can simply be put together. Accepted: up to about 1,000 small rows travel to the service for 5 lines.
- `ADR-dashboard-004`: the period, the ranking and their shapes are in `Shared.Application/Market`
  - Why: the same business rules hold for both sides. Two copies could rank ties differently. Accepted: a change there touches two services.
- `ADR-dashboard-005`: agency sales come from `ImportedVehicles` (`SoldAt`, `SalePrice`), manufacturer sales from `BuyRequestItems` of accepted buy requests (`DecidedAt`, `UnitPrice`)
  - Why: they are written in the same save as the sale. Orders miss direct sales. `TotalAmount` can't be combined with a count of vehicles without counting it more than once.
- `ADR-dashboard-006`: the dashboard uses the first valid login in the browser, and has no account menu
  - Why: all accounts get the same figures, so there is nothing to choose. If a service refuses that login, the next valid one is used.
- `ADR-dashboard-007`: the period is chosen with a year list (all time, this year and the 9 before) and a month list
  - Why: Firefox and Safari have no month field on a computer. The services accept any year. Accepted: the lists end at 10 years, twice the history of the seeded data.

### API contracts

Any valid login, in the existing `ApiResponse` envelope. The same calls exist in both services.

| Call | Query | Answer | Refused (400) when |
|---|---|---|---|
| `GET /api/market/sales` | `year?`, `month?`. Neither = all time | `{ vehiclesSold, salesValue, top: [{ name, vehiclesSold, salesValue }] }` | month without year, month outside 1 to 12, year below 1, period in the future |
| `GET /api/market/stock` | | `[{ name, vehiclesInStock }]` | |

A period runs from its first moment in UTC up to, but not including, the first moment of the next one. Company ids are left out: they are tenant ids, and nobody needs them here.

### Components

| Part | Responsibility |
|---|---|
| `Shared.Application/Market/SalesPeriod.cs` | Makes a period from year and month, or says why it can't |
| `Shared.Application/Market/MarketRanking.cs` | Top 5 and totals from the groups, and the answer shapes |
| `IMarketRepository`, `MarketRepository` (each service) | The two grouped queries |
| `GetMarketSalesQuery`, `GetMarketStockQuery` (each service) | Handlers |
| `MarketController` (each service) | The two calls |
| `core/accounts.ts`, `core/session.service.ts` | The first valid login of any role |
| `shared/sign-in.ts` | Can also be used without an area: any role, log in only |
| `pages/dashboard/period.ts`, `loaded.ts` | The choices of the two lists; one answer with loading and error, latest request wins |
| `pages/dashboard/dashboard.ts`, `figures.ts` | Header and login; the figures |

### UI design

Design link: none. It uses the colours, cards and tables of the app, with a neutral accent, because the dashboard belongs to no platform.

One page: header "Dashboard"; section **Sales** with the year and month lists above two cards (agencies, manufacturers), each with two totals and the ranking; section **In stock now** with two cards. A ranking is a table with rank, name and vehicles, with a thin bar per row for comparison, and the sales value in the sales cards. The cards are below each other on small screens. A card whose answer failed says so and offers to try again. The page says that months follow UTC, because the tables of the other areas show local time.

Without a valid login, the page shows the log-in form, with links to Manufacturer and Agency for registering.

## 4. Alternatives Considered

- A dashboard service with its own copy of the figures. Fast, but it is a pattern for a problem the user wants to see first.
- Only the top 5 and the total from the database, in two queries. Fewer rows, but twice the scan and room for the two to disagree.
- Ranking orders from the Sales service. It has one database, but direct sales and seeded sales have no order.

## 5. Implementation Map

| Order | Files | ADR / BR |
|---|---|---|
| 1 | `src/Shared/Shared.Application/Market/**`, `tests/Shared.Tests/Market/**` | BR 005 to 009, 013; ADR 003, 004 |
| 2 | `src/Services/Manufacturer/**`, `tests/IntegrationTests/MarketTests.cs` | BR 001, 004, 010, 012; ADR 005 |
| 3 | `src/Services/Agency/**`, `MarketTests.cs` | BR 001, 003, 010, 011, 012; ADR 002, 005 |
| 4 | `src/Frontend/src/app/**` | BR 001, 002, 006, 010, 011; ADR 001, 006, 007 |
| 5 | READMEs, `.http` files, `known-problems.md` | NFR 003 |

## 6. Test Strategy

- Unit tests for the period and the ranking; Node tests for the login choice, the period lists and `loaded.ts`.
- Integration tests for both services: every role, both shards, a broken shard, refused periods, what counts as a sale and as stock.
- Manual: the built app at 1280 and 375 px, light and dark, with one service stopped.

## 7. Risks

| Risk | Handling |
|---|---|
| With the full test data a query can pass 30 seconds, and the service may then try it again before it gives up | Accepted by the user (no index). Listed in known problems |
| The per-agency filter is off in one repository | Only grouped figures leave it, and a test checks that no other data does |

## 8. Open Questions

None.
