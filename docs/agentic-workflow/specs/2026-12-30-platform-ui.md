---
doc-id: 2026-12-30-platform-ui
status: ready
---

# Spec: Manufacturer and Agency platforms

Marked ready by Claude on the user's instruction (2026-12-30: "mark it as ready yourself and continue until done").

## 1. Problem & Why

The Manufacturer and Agency areas look like an API tester. Real work, demo data and developer settings are mixed, most records can be created but not corrected or removed, and one shared account has to be changed every time the user moves between areas.

They should work like the platforms a manufacturer and an agency would really use, with every kind of record managed in a table. Everything that generates data or simulates something belongs in the Lab.

Rules marked _(suggested)_ were proposed during discovery and agreed by all reviewers. The others are the user's own choices.

## 2. User Stories

| ID | User Story | Related BRs |
|----|------------|-------------|
| US-01 | As a manufacturer, I want to manage my catalog and stock, so that agencies buy what I really have | BR-platform-ui-001, BR-platform-ui-003, BR-platform-ui-004, BR-platform-ui-005, BR-platform-ui-006, BR-platform-ui-007, BR-platform-ui-008, BR-platform-ui-009, BR-platform-ui-010 |
| US-02 | As an agency, I want to manage my customers, stock and sales, so that I can run my shop from one place | BR-platform-ui-002, BR-platform-ui-007, BR-platform-ui-008, BR-platform-ui-011, BR-platform-ui-012, BR-platform-ui-013, BR-platform-ui-014, BR-platform-ui-015, BR-platform-ui-016 |
| US-03 | As the developer, I want each area to keep its own account, so that I don't choose one again every time I move | BR-platform-ui-017, BR-platform-ui-018, BR-platform-ui-019, BR-platform-ui-020, BR-platform-ui-021, BR-platform-ui-022 |
| US-04 | As the developer, I want generated data and simulations in the Lab, so that the platforms feel real | BR-platform-ui-023, BR-platform-ui-024, BR-platform-ui-025 |

## 3. Business Rules

### Managing records

- `BR-platform-ui-001` — A manufacturer can create, view, correct and delete its models, variants and vehicles.
  - ✅ A model is renamed from "Vios" to "Vios 2027" → the new name shows everywhere the manufacturer looks
  - ❌ A manufacturer tries to change another manufacturer's model → refused, nothing changes
- `BR-platform-ui-002` — An agency can create, view, correct and delete its customers.
  - ✅ A customer's phone number is corrected → saved
  - ❌ An agency tries to change another agency's customer → not found, nothing changes
- `BR-platform-ui-003` — A model that still has variants can't be deleted.
  - ✅ A model whose only variant was deleted → deleted
  - ❌ A model with 2 variants → refused, saying it has 2 variants
- `BR-platform-ui-004` — A variant that still has vehicles, sold ones included, can't be deleted.
  - ✅ A variant whose only vehicle was deleted → deleted
  - ❌ A variant with one sold vehicle and none available → refused, saying it has 1 vehicle
- `BR-platform-ui-005` — A model name is unique within one manufacturer, ignoring upper and lower case. _(suggested for corrections)_
  - ✅ "civic" is corrected to "Civic" on the same model → saved
  - ✅ The name of a deleted model is used again → saved
  - ❌ A model gets the name of another model of the same manufacturer → refused
- `BR-platform-ui-006` — A new variant price applies only to later purchases.
  - ✅ The price goes from 25,000 to 27,000 → the next import costs 27,000
  - ❌ An older buy request at 25,000 → keeps 25,000
- `BR-platform-ui-007` — A correction must meet the same requirements as a new record. _(suggested)_
  - ✅ A record is saved without changes → accepted
  - ❌ A variant price of 0 or an empty customer name → refused
- `BR-platform-ui-008` — A manufacturer or agency can correct its own profile.
  - ✅ An agency changes its address → saved
  - ❌ A correction before the profile exists → refused
- `BR-platform-ui-009` — Finished business records can't be changed or deleted: buy requests, orders, transactions and imported vehicles. _(suggested)_
  - ✅ A manufacturer looks up last month's buy request → shown as it was accepted
  - ❌ An agency wants to remove a transaction → not possible
- `BR-platform-ui-010` — A vehicle that an agency bought can't be corrected or deleted by the manufacturer.
  - ✅ An available vehicle with a wrong VIN → can be corrected
  - ❌ An agency buys the vehicle while the manufacturer is correcting it → the correction is refused

### The agency's customers and sales

- `BR-platform-ui-011` — A customer with a completed purchase can't be deleted.
  - ✅ A customer without purchases → deleted
  - ✅ A customer with only failed orders → deleted, and the orders stay _(suggested)_
  - ❌ A customer who bought a vehicle → refused, saying the customer has purchases
- `BR-platform-ui-012` — An agency sells a vehicle through an order, which charges the customer.
  - ✅ The payment is approved → the order is completed, the vehicle is sold and a sale transaction exists
  - ❌ A price of 0 → refused, no order is made
- `BR-platform-ui-013` — A sale that didn't complete is reported as failed, with the reason.
  - ✅ The payment is declined → the agency is told that the sale failed because the payment was declined
  - ❌ The payment is declined → never reported as a success
- `BR-platform-ui-014` — Only a vehicle in stock can be offered for sale.
  - ✅ A vehicle in stock → can be sold
  - ❌ A vehicle reserved by a failed order → can't be sold, and is shown as reserved
- `BR-platform-ui-015` — An agency can look up all its orders, with vehicle, customer, amount, outcome and date. _(suggested: all instead of the latest 20)_
  - ✅ An agency has 45 orders → the oldest one can be found
  - ❌ The customer of a failed order was deleted → the order is still shown, with the customer's number
- `BR-platform-ui-016` — Any customer of the agency can be chosen for a sale. _(suggested)_
  - ✅ An agency has 150 customers → the 101st can be found by name and chosen

### One account per area

- `BR-platform-ui-017` — The Manufacturer area, the Agency area and the Lab each remember their own account.
  - ✅ The user works as `toyota` in Manufacturer and `hanoi-cars` in Agency, moves back and forth and reloads → both are kept
  - ❌ Another account is chosen in Agency → Manufacturer and the Lab don't change
- `BR-platform-ui-018` — The Lab remembers one admin and one agency account at the same time. _(suggested)_
  - ✅ The admin makes payments fail, then the agency tries a sale → no account has to be changed
- `BR-platform-ui-019` — An area only offers accounts with the role it needs.
  - ✅ Two manufacturers and one agency are logged in → Manufacturer offers the two manufacturers
  - ❌ An agency account in Manufacturer → not offered
- `BR-platform-ui-020` — An area without a valid login asks for one. _(suggested)_
  - ✅ No agency account yet → the Agency area lets the user log in or register
  - ❌ The login has expired → the area asks to log in again, and doesn't look as if there were no data
- `BR-platform-ui-021` — An area never replaces a chosen account by itself. _(suggested)_
  - ✅ The user logs in to a first agency account in Agency → the Lab, which has no agency yet, uses it too
  - ❌ A second agency account is added in Agency → the Lab keeps the first
  - ❌ The chosen account is forgotten → the area has no account, instead of silently using another
- `BR-platform-ui-022` — After an account change, nothing of the previous account is shown or used. _(suggested)_
  - ✅ The user changes from agency A to B while A's stock is loading → A's vehicles never appear
  - ❌ A half-typed customer for A → not saved for B

### What belongs in the Lab

- `BR-platform-ui-023` — Everything that generates data, simulates behaviour or puts load on the services is in the Lab only.
  - ✅ Demo data, mock vehicles, vehicle sync, payment behaviour, load tests and service addresses → in the Lab
  - ❌ A generated VIN for a new vehicle in the Manufacturer area → not available, the manufacturer enters the real one
- `BR-platform-ui-024` — Demo data can be made without being logged in. _(suggested)_
  - ✅ Demo data is made twice → two independent manufacturer and agency pairs
  - ❌ It fails halfway → the finished steps are shown
- `BR-platform-ui-025` — A new manufacturer or agency makes its profile before anything else.
  - ✅ A newly registered agency → asked for its profile first, then sees its shop
  - ❌ A model before the profile exists → refused

## 4. Design Requirements / NFR

- `NFR-platform-ui-001` (Compatibility) — Existing API calls keep working for the load tests, the Sales service and the seeder.
- `NFR-platform-ui-002` (Load) — An area only loads what the user is looking at, because the browser shares the Manufacturer service's limit of 100 requests a minute with other callers.
- `NFR-platform-ui-003` (Data) — No database schema change.
- `NFR-platform-ui-004` (Usability) — Usable at a width of 375 px, in light and dark mode, and with the keyboard. _(suggested)_

## 5. Out of Scope

- Cancelling orders, refunds, releasing reserved vehicles, returning stock
- Deleting profiles or accounts, and an admin area for managing accounts
- Resilience or consistency patterns. New problems are added to `docs/technical/known-problems.md`
- The agency's name on buy requests: the Manufacturer service doesn't know it
- Moving a variant to another model or a vehicle to another variant
- Unique variant names within a model: not required today either

## 6. Open Questions

| # | Question | Type | Blocking? | Owner | Resolution |
|---|----------|------|-----------|-------|------------|
| OQ-01 | What happens when something in use is deleted? | Business | ✅ | User | Refused, with the reason |
| OQ-02 | Does the Agency area sell directly or through Sales and Payment? | Business | ✅ | User | Through Sales and Payment |
| OQ-03 | Does the direct sale disappear from the Agency service? | Technical | ❌ | Tech-design | No. Sales and the load tests use it. Only the Agency area stops using it |

## 7. Dependencies

N/A
