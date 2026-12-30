---
doc-id: 2026-12-30-main-control
status: ready
---

# Spec: Main control and the wipe

Marked ready by Claude, following the user's choice for the feature before this one (2026-12-30: "mark it as ready yourself and continue until done").

## 1. Problem & Why

Load tests, demo data and mock vehicles pile up. A new load test or a new set of data then starts on top of the old rows, and the only way to an empty system is a console program that skips Sync, Sales and Payment. The Lab gets one place that controls the data: it makes it and it wipes it.

Rules marked _(suggested)_ are Claude's. The others are the user's.

## 2. User Stories

| ID | User Story | Related BRs |
|----|------------|-------------|
| US-01 | As the developer, I want to wipe all data from the Lab, so that a load test or new data starts from nothing | BR-main-control-001, BR-main-control-002, BR-main-control-003, BR-main-control-004, BR-main-control-005, BR-main-control-006 |
| US-02 | As the developer, I want one place in the Lab for making and wiping data, so that I don't have to search for it | BR-main-control-007 |

## 3. Business Rules

- `BR-main-control-001` — A wipe deletes all rows of all services: accounts, manufacturers, agencies, vehicles, purchases, customers, sales, orders, payments and the vehicle copies in Sync. New rows are numbered from 1 again.
  - ✅ Two agencies in different databases and a manufacturer with vehicles, then a wipe → none of them is left, and the first new vehicle gets number 1
  - ❌ The database structure and its history of changes → stay
- `BR-main-control-002` — A wipe needs the wipe password, a fixed one. The services check it.
  - ✅ The right password → everything is deleted
  - ❌ A wrong or empty password → refused, and nothing is deleted
- `BR-main-control-003` — Before the wipe, a warning says what is deleted, what stays, and that it can't be undone.
  - ✅ The developer reads the warning and stops → nothing is deleted
- `BR-main-control-004` — Only the admin can wipe. _(suggested)_
  - ❌ A manufacturer or an agency with the right password → refused
- `BR-main-control-005` — No wipe while a load test runs. _(suggested)_
  - ❌ A load test is running → refused, with the advice to stop it first
  - ✅ The service that runs load tests isn't started → the wipe works
- `BR-main-control-006` — After a wipe, the browser forgets the manufacturer and agency accounts, because they no longer exist. The admin stays logged in. _(suggested)_
  - ✅ After a wipe the manufacturer platform asks to log in, and the Lab still works
- `BR-main-control-007` — The part of the Lab that makes demo data is called "Main control" and also holds the wipe.

## 4. Design Requirements / NFR

- `NFR-main-control-001` (Data) — Each database is wiped completely or not at all.

## 5. Out of Scope

- The results of earlier load tests and the monitoring data: they stay, to compare with.
- Undoing a wipe that stopped halfway through the services. Wiping again finishes it.
- Filling the databases with the large data set: the console program still does that.

## 6. Open Questions

None.

## 7. Dependencies

N/A
