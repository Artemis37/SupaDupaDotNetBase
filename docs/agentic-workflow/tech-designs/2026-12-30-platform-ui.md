---
doc-id: 2026-12-30-platform-ui
status: ready
---

# Technical Design: Manufacturer and Agency platforms

Spec: `docs/agentic-workflow/specs/2026-12-30-platform-ui.md`. Marked ready by Claude on the user's instruction.

## 1. Overview

The three services get the missing edit, delete and list calls. The frontend is rebuilt around three areas (Manufacturer, Agency, Lab), each with its own account and its own sections. A screen gets an API client that is tied to one account, instead of all screens sharing one active account.

## 2. Context & High-Level Architecture

```mermaid
flowchart LR
    subgraph browser["Frontend"]
        ACC["SessionService<br/>accounts + one choice per area"]
        M["Manufacturer area"] & A["Agency area"] & L["Lab<br/>admin + agency"]
        ACC --> M & A & L
    end
    M --> MS["Manufacturer"]
    A -- "catalog" --> MS
    A -- "stock, customers, transactions, import" --> AS["Agency"]
    A -- "sell, orders" --> SS["Sales"] --> AS
    SS --> P["Payment"]
    L -- "admin" --> MS & P & SY["Sync"] & LT["LoadTest"]
    L -- "agency" --> SS & AS
```

## 3. Proposed Solution

### Architecture decisions

- `ADR-platform-ui-001`: an API client belongs to one account for as long as it lives. An area is rebuilt when its account changes
  - Why: late answers and half-typed forms belong to screens that no longer exist, and a sale that is still running keeps the account that started it. No screen needs its own check.
  - Accepted: filters are lost on an account change.
- `ADR-platform-ui-002`: the choice per area is stored with the accounts in the browser, and storage is read again before every write
  - Why: another window can't lose its accounts. Accepted: two windows see each other's choices only after a reload.
- `ADR-platform-ui-003`: `GET /api/orders` becomes paged, instead of adding a second list call
  - Why: only the Lab page and one test use it. The load tests don't. Accepted: those two change with it.
- `ADR-platform-ui-004`: the browser adds vehicle and customer names to orders, by asking Agency for the ids on the page
  - Why: Sales stores ids only, and storing names there would need a schema change. Accepted: two more calls per page of orders, and a deleted customer shows as a number.
- `ADR-platform-ui-005`: the usage checks before a delete are simple reads before the save
  - Why: this project builds the naive version first. Accepted: a race is possible, listed in known problems.
- `ADR-platform-ui-006`: `POST /api/inventory/{id}/sell` stays as it is
  - Why: Sales and the load tests call it with the agency's login. Only the Agency area stops using it.
- `ADR-platform-ui-007`: the frontend's own logic is tested with Node's built-in test runner
  - Why: it runs TypeScript without new packages, and the lockfile has a pending change in the main checkout. Accepted: components are checked in the browser instead.
- `ADR-platform-ui-008`: models and variants are searched and paged in the browser
  - Why: `GET /api/models` already returns all of them and the load tests rely on its shape. The largest seeded manufacturer has about 340 models.

### API contracts

All answers use the existing `ApiResponse` envelope. A refused change is a 400 with the reason, as today.

| Call | Body or query | Refused when |
|---|---|---|
| `PUT /api/manufacturers/me` | `{ name, country? }` | no profile, invalid |
| `PUT /api/models/{id}` | `{ name, type }` | not found, another owner, name of another model |
| `DELETE /api/models/{id}` | | not found, another owner, `Model has 2 variants and can't be deleted` |
| `PUT /api/models/{modelId}/variants/{id}` | `{ name, price }` | not found (also when it belongs to another model), another owner, price ≤ 0 |
| `DELETE /api/models/{modelId}/variants/{id}` | | the same, `Variant has 1 vehicle and can't be deleted` |
| `PUT /api/agencies/me` | `{ name, address? }` | no profile, invalid |
| `PUT /api/customers/{id}` | `{ fullName, email?, phoneNumber? }` | not found, invalid |
| `DELETE /api/customers/{id}` | | not found, `Customer has purchases and can't be deleted` |
| `GET /api/customers`, `GET /api/inventory` | new optional `ids` (repeated, at most 100) | |
| `GET /api/orders` | `status?`, `pageNumber = 1`, `pageSize = 10` (1 to 100) → `PagedResult<Order>`, newest first | |

### Frontend components

| Part | Responsibility |
|---|---|
| `core/accounts.ts` | Plain functions on the stored state: add, choose, forget, combine with another window's accounts, read the old format |
| `core/session.service.ts` | Signals around it: `accounts(role)`, `selected(area)`, `isExpired` |
| `core/api.service.ts` | `ApiFactory.for(token)` makes an `ApiService`; `provideApi(area)` gives a workspace the client of its account. Replaces the auth interceptor |
| `shared/paged-list.ts` | One table's state: page, filter, loading, error. The latest request wins, an empty page falls back to the previous one |
| `shared/area.ts` | Area header with the account menu; asks to log in or register when there is no valid login; rebuilds its content per account |
| `shared/dialog.ts`, `confirm.ts`, `picker.ts`, `toasts.ts` | Native dialog, delete confirmation, searchable choice, success messages |
| `pages/manufacturer/*`, `pages/agency/*`, `pages/lab/*` | One component per section below |

`Area` is `manufacturer`, `agency`, `labAdmin` or `labAgency`.

### Data flow of a sale

```mermaid
sequenceDiagram
    participant U as Agency area
    participant S as Sales
    participant A as Agency
    participant P as Payment
    U->>S: POST /api/orders
    S->>A: reserve
    S->>P: charge
    S->>A: sell
    S-->>U: 200, status Completed or Failed + reason
    U->>U: Completed → success. Failed → error with the reason
    U->>A: reload stock
```

### UI design

Design link: none. The screens below follow from the spec. Platform: the existing Angular 22 app and its colour variables, light and dark. Each area has its own accent colour.

Layout: top bar with the three areas; below it the area's company name and account menu; sections on the left (a scrolling row on small screens); then the section with a title, one main action, filters and a table. New and edit open in a dialog. Delete asks first. The request log is a toggle in the top bar, off by default.

| Section | Purpose |
|---|---|
| Manufacturer: Vehicles (first) | Table with search by VIN, variant and status filter; add, edit, delete. Sold vehicles have no actions |
| Manufacturer: Models | Table with search; a row opens to its variants; add, edit, delete for both |
| Manufacturer: Buy requests | Table; a row opens to its vehicles |
| Manufacturer: Company | Profile with edit |
| Agency: Inventory (first) | Table with search and status; sell a vehicle in stock |
| Agency: Buy vehicles | Catalog of all manufacturers with search and type; import a quantity |
| Agency: Customers | Table with search; add, edit, delete |
| Agency: Orders | Table with status filter and failure reason |
| Agency: Transactions | Table with type filter |
| Agency: Company | Profile with edit |
| Lab: Demo data | Make a demo pair; mock vehicles (admin); import by vehicle id (agency) |
| Lab: Sync and payments | Vehicle sync and payment behaviour (admin) |
| Lab: Load tests | As today (admin) |
| Lab: Sale across services | As today (agency) |
| Lab: Service addresses | As today |

The Account page goes away. Log in, register and forget move to the account menu of each area.

## 4. Alternatives Considered

- One shared active account that changes with the area. Smallest change, but a request that is still running could continue with the wrong account.
- A component library (Angular Material). More finished parts, but a large new dependency for five small components.
- An orders list built by Sales with names from Agency. One call for the browser, but it makes the orders list fail when Agency is down.

## 5. Implementation Map

| Order | Files | ADR / BR |
|---|---|---|
| 1 | `src/Services/Manufacturer/**`, `tests/IntegrationTests/ManufacturerTests.cs` | BR 001, 003 to 008; ADR 005 |
| 2 | `src/Services/Agency/**`, `src/Services/Sales/Sales.Api/Controllers/OrdersController.cs`, `AgencyTests.cs`, `SalesTests.cs` | BR 002, 007, 008, 011, 015; ADR 003, 004, 006 |
| 3 | `src/Frontend/src/app/{core,shared}/**`, app shell, styles | BR 017 to 022; ADR 001, 002, 007 |
| 4 | `pages/manufacturer/**` | BR 001, 009, 010, 023, 025; ADR 008 |
| 5 | `pages/agency/**` | BR 002, 009, 012 to 016, 025 |
| 6 | `pages/lab/**`, READMEs, `known-problems.md` | BR 018, 023, 024 |

## 6. Test Strategy

- Integration tests per service for every new call: success, each refusal, another owner.
- Node tests for `accounts.ts` and `paged-list.ts`.
- Manual: the built app against the Docker stacks, at 1280 and 375 px, light and dark: both platforms, a failed payment, two accounts per area.

## 7. Risks

| Risk | Handling |
|---|---|
| The running containers have the old services | Run the new Manufacturer, Agency and Sales next to them for checking, on other ports |
| Many tables call the Manufacturer service, which allows 100 requests a minute | Only the open section loads; search waits 300 ms after typing |

## 8. Open Questions

None.
