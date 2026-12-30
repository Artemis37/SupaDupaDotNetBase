---
doc-id: 2026-12-30-main-control
status: ready
---

# Main Control and the Wipe Implementation Plan

> Marked ready by Claude, see the spec.

**Goal:** One place in the Lab that makes data and wipes all of it.

**Architecture:** see `docs/agentic-workflow/tech-designs/2026-12-30-main-control.md`.

## Global Constraints

- `NFR-main-control-001` (Data) — Each database is wiped completely or not at all.
- No new packages, no database schema change. New problems go to `docs/technical/known-problems.md` without naming a solution.

### Task 1: Wipe in every service

**Owns:** `@BR-main-control-001`, `@BR-main-control-002`, `@BR-main-control-004` | `@ADR-main-control-001`, `@ADR-main-control-002`, `@ADR-main-control-003`

- [x] Failing tests in `tests/IntegrationTests/WipeTests.cs`: all services empty after a wipe, both shards; wrong and empty password; other roles
- [x] `Shared.Infrastructure/Data/DatabaseWipe.cs` with the SQL from the seeder, which uses it from there
- [x] `Shared.Web/Controllers/WipeControllerBase.cs` and a `WipeController` in the six services
- [x] Tests pass

### Task 2: [UI] Main control

Screens: Main control, Wipe dialog.

**Owns:** `@BR-main-control-003`, `@BR-main-control-005`, `@BR-main-control-006`, `@BR-main-control-007`

- [x] Failing test in `accounts.spec.ts`: only the admin accounts are kept
- [x] Rename the page and its path, add `wipe.ts` with the card and the dialog
- [x] `npm test` and `npm run build` pass

### Task 3: Docs and check

- [x] README files, glossary, known problems 33 and 34
- [x] The real SQL and the screens on a separate SQL Server
