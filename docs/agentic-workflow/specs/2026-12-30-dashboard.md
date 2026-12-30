---
doc-id: 2026-12-30-dashboard
status: ready
---

# Spec: Dashboard

Marked ready by Claude on the user's instruction (2026-12-30: "mark the doc ready yourself then continue until done").

## 1. Problem & Why

Every area shows the records of one company. Nobody can see who sells the most, how much is sold in total, or who has the most vehicles left to sell.

The dashboard answers these questions across all companies, for everyone who is logged in.

Rules marked _(suggested)_ came from the reviews during discovery. The others are the user's own choices.

## 2. User Stories

| ID | User Story | Related BRs |
|----|------------|-------------|
| US-01 | As any account, I want to see who sells the most in a month, a year or all time, so that I know who leads the market | BR-dashboard-001, BR-dashboard-002, BR-dashboard-003, BR-dashboard-004, BR-dashboard-006, BR-dashboard-007, BR-dashboard-008, BR-dashboard-009, BR-dashboard-011, BR-dashboard-012 |
| US-02 | As any account, I want to see how much is sold in total, so that I know the size of the market | BR-dashboard-001, BR-dashboard-005, BR-dashboard-006, BR-dashboard-007, BR-dashboard-011 |
| US-03 | As any account, I want to see who has the most vehicles in stock, so that I know where vehicles are available | BR-dashboard-001, BR-dashboard-009, BR-dashboard-010, BR-dashboard-011, BR-dashboard-012, BR-dashboard-013 |

## 3. Business Rules

### Who sees it

- `BR-dashboard-001` — Every logged-in account can see the dashboard, with the same figures for all.
  - ✅ A manufacturer, an agency and the admin look at November 2026 → identical figures
  - ✅ One login has expired and another is still valid → figures are given
  - ✅ An agency that has no profile yet → figures are given
  - ❌ Nobody is logged in, or every login has expired → asked to log in, no figures
- `BR-dashboard-002` — The dashboard comes before all other areas, and the app starts with it.
  - ✅ The app is opened without naming an area → the dashboard for the current month
  - ❌ The app is opened with a link to the Agency area → the Agency area, not the dashboard

### Sales

- `BR-dashboard-003` — The dashboard ranks the 5 agencies that sold the most vehicles to customers in the period, each with its sales value.
  - ✅ Agency A sells 12 vehicles for 300,000 and agency B sells 10 for 500,000 → A comes first
  - ❌ An order fails after the customer was charged → not counted as a sale
- `BR-dashboard-004` — The dashboard ranks the 5 manufacturers that sold the most vehicles to agencies in the period, each with its sales value.
  - ✅ An agency buys 3 vehicles at 25,000 in one buy request → 3 vehicles and 75,000 for the manufacturer
  - ✅ A price changes after a sale → the sale keeps its old amount _(suggested)_
  - ✅ A sold vehicle never reached the agency's stock → still counted for the manufacturer _(suggested)_
- `BR-dashboard-005` — The dashboard gives the number of vehicles sold and the sales value of all agencies together, and separately of all manufacturers together.
  - ✅ 8 agencies sold vehicles → the agencies' total covers all 8, not only the 5 in the ranking
  - ❌ A manufacturer sells a vehicle to an agency, which sells it to a customer → once in each total, never both in one total
- `BR-dashboard-006` — Sales figures cover one month, one year or all time, up to today.
  - ✅ The current month → the sales so far
  - ✅ 2025 → all sales of that year
  - ❌ A month in the future, or a month 13 → refused
- `BR-dashboard-007` — A sale belongs to the month and year in which it happened, in UTC. _(suggested)_
  - ✅ A sale on 30 November at 23:59:59 UTC → November
  - ✅ An agency buys a vehicle in October and sells it in November → October for the manufacturer, November for the agency
  - ❌ A sale on 1 December at 02:00 in Hanoi, which is 30 November in UTC → not in December
- `BR-dashboard-008` — Companies that sold equally many vehicles are ranked by sales value, highest first, and then by name. _(suggested)_
  - ✅ A and B both sold 10 vehicles, B for more money → B comes before A
  - ❌ The fifth and sixth company sold equally many → still 5 companies
- `BR-dashboard-009` — A ranking only contains companies that have something to count. _(suggested)_
  - ✅ Only 3 agencies sold a vehicle in the period → 3 agencies
  - ✅ Nobody sold anything in the period → totals of 0 and empty rankings
  - ❌ A manufacturer with no vehicle in stock → not in the stock ranking

### Stock

- `BR-dashboard-010` — The dashboard ranks the 5 agencies and the 5 manufacturers with the most vehicles in stock now.
  - ✅ November 2025 is chosen for the sales → the stock is still today's
  - ❌ A vehicle that is sold, deleted or reserved by an order → not counted
- `BR-dashboard-013` — Companies with equally many vehicles in stock are ranked by name. _(suggested)_
  - ✅ "Alpha" and "Beta" both have 20 vehicles → "Alpha" comes first

### What it says and doesn't say

- `BR-dashboard-011` — Figures that can't be determined completely are reported as unavailable. _(suggested)_
  - ✅ The agencies' figures can't be read → they are unavailable, and the manufacturers' figures are still given
  - ❌ The data of only some agencies can be read → no ranking or total made from that part
  - ❌ Figures are unavailable → never reported as 0
- `BR-dashboard-012` — About a single company, the dashboard only reveals its name, vehicles sold, sales value and vehicles in stock. _(suggested)_
  - ✅ An agency looks at the ranking → it sees the sales value of a competitor
  - ❌ Customers, VINs, purchase prices, profit, or which agency bought from which manufacturer → not revealed

## 4. Design Requirements / NFR

- `NFR-dashboard-001` (Data) — No database schema change, so no new index either.
- `NFR-dashboard-002` (Load) — Figures are read only when someone looks at them: no automatic refresh, and another period doesn't read the stock again.
- `NFR-dashboard-003` (Simplicity) — The simplest version. Slow queries and other weaknesses are added to the list of known problems instead of being solved.
- `NFR-dashboard-004` (Usability) — Usable at a width of 375 px, in light and dark mode, and with the keyboard.

## 5. Out of Scope

- Top models, sales over time, ranking by sales value
- A company's own rank
- Stock in the past: only today's stock is known
- Profit
- Leaving out demo or load-test companies
- Differences between what a manufacturer sold and what an agency received (known problems 17 and 25)

## 6. Open Questions

| # | Question | Type | Blocking? | Owner | Resolution |
|---|----------|------|-----------|-------|------------|
| OQ-01 | Which measure decides the ranking? | Business | ✅ | User | Vehicles sold, with the sales value next to it |
| OQ-02 | Who may see figures of competitors? | Business | ✅ | User | Every logged-in account |
| OQ-03 | One company or five with the most stock? | Business | ✅ | User | Five of each |
| OQ-04 | May an index be added for the manufacturers' stock? | Technical | ✅ | User | No. With the full test data the figures may be slow or unavailable |

The Dashboard has no account of its own, so BR-platform-ui-017, BR-platform-ui-019 and BR-platform-ui-021 don't apply to it. They stay as they are for the other areas.

## 7. Dependencies

N/A
