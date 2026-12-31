---
doc-id: 2026-12-30-main-control
status: ready
---

# Technical Design: Main control and the wipe

Spec: `docs/agentic-workflow/specs/2026-12-30-main-control.md`. Marked ready by Claude, see there.

## 1. Overview

Each of the six services with a database gets `POST /api/wipe`, which empties its own database. The Lab calls them one after another.

## 2. Context & High-Level Architecture

```mermaid
flowchart LR
    UI["Lab, Main control"] -- "1. is a load test running?" --> LT["LoadTest"]
    UI -- "2. POST /api/wipe { password }, one by one" --> I["Identity"] & M["Manufacturer"] & A["Agency<br/>both shards"] & S["Sales"] & P["Payment"] & Y["Sync"]
    I & M & A & S & P & Y --> DB[("own database")]
```

## 3. Proposed Solution

- `ADR-main-control-001`: every service wipes its own database, and the browser calls them in turn
  - Why: a service is the only one that knows its database, and no service gets the connection strings of the others.
  - Accepted: a wipe can stop halfway when a service is down (known problem 33). Every step can be repeated.
- `ADR-main-control-002`: the SQL of the seeder's wipe moves to `Shared.Infrastructure`, and both use it
  - Why: it already does what is needed in one transaction: drop the foreign keys, truncate, put the keys back.
  - Accepted: it only runs on SQL Server, so the tests on SQLite replace it, like they replace the provider. The real SQL is checked against a SQL Server by hand.
- `ADR-main-control-003`: the password is the setting `WipePassword` of each service (changed on 2026-12-31, it was a constant in the code)
  - Why: the user asked for it. It guards against a mistaken click; the admin login guards against other people.
  - Accepted: it has to be the same in six services. One without it refuses every wipe.
- Order: Identity first, so that nobody logs in anymore; Sync last, so that it can't copy vehicles that are about to go.

### UI design

| Screen | Purpose |
|--------|---------|
| Main control | Make a demo pair, mock vehicles, import by vehicle id, and at the bottom the card "Wipe all data" (admin) with a red button |
| Wipe dialog | What is deleted, what stays, the wipe password. A refusal shows in the dialog |

`/lab/demo-data` becomes `/lab/main-control`. Old links land there, since it is the first part of the Lab.

## 4. Alternatives

- LoadTest wipes all databases itself: one call, but it would need every connection string.
- `DELETE FROM` per table through EF Core: works on every database, but takes minutes on millions of rows.

## 5. Test Strategy

- Integration tests: the endpoint per service, password, role, both shards.
- Frontend unit tests: which accounts are forgotten.
- By hand on a separate SQL Server: the real SQL, the screens, 375 px, dark mode.

## 6. Risks

Someone who works during the wipe can leave rows behind (known problem 34).
