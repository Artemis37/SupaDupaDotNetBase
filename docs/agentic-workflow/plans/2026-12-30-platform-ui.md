---
doc-id: 2026-12-30-platform-ui
status: ready
---

# Manufacturer and Agency Platforms Implementation Plan

> Marked ready by Claude on the user's instruction.
> **For agentic workers:** REQUIRED SUB-SKILL: Use `exec-plan`. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Two platforms with full tables for every kind of record, one account per area, and everything artificial in the Lab.

**Architecture:** see the tech-design (`docs/agentic-workflow/tech-designs/2026-12-30-platform-ui.md`). Services first, then the frontend's shared parts, then one area at a time. The app builds and works after every task.

**Tech Stack:** .NET 10, EF Core, NUnit; Angular 22 (standalone components, signals, template-driven forms), plain CSS, Node 26 test runner.

## Global Constraints

- `NFR-platform-ui-001` (Compatibility) — Existing API calls keep working for the load tests, the Sales service and the seeder.
- `NFR-platform-ui-002` (Load) — An area only loads what the user is looking at, because the browser shares the Manufacturer service's limit of 100 requests a minute with other callers.
- `NFR-platform-ui-003` (Data) — No database schema change.
- `NFR-platform-ui-004` (Usability) — Usable at a width of 375 px, in light and dark mode, and with the keyboard.
- No resilience or consistency patterns (outbox, retry, idempotency, locks). List new problems in `docs/technical/known-problems.md` without naming the pattern that would solve them.
- No new npm or NuGet packages. Never commit a change to `src/Frontend/package-lock.json` or `src/Frontend/angular.json`: the main checkout has its own pending changes there.
- Text on screen: plain words, sentence case, says what happens. No exclamation marks.
- Annotate each owned id in code and test: `// @BR-platform-ui-NNN`, `// @ADR-platform-ui-NNN`. Frontend rules without a test runner for components are annotated in code only.

### Task 1: Manufacturer API, edit and delete

**Files:**
- Create in `src/Services/Manufacturer/Manufacturer.Application/Commands/`: `UpdateManufacturerProfileCommand.cs`, `UpdateVehicleModelCommand.cs`, `DeleteVehicleModelCommand.cs`, `UpdateVehicleVariantCommand.cs`, `DeleteVehicleVariantCommand.cs`
- Modify: `Dtos/Dtos.cs` (request bodies), `Manufacturer.Domain/Repositories/Repositories.cs`, `Manufacturer.Infrastructure/Repositories/Repositories.cs`, `Controllers/ManufacturersController.cs`, `Controllers/VehicleModelsController.cs`
- Test: `tests/IntegrationTests/ManufacturerTests.cs`

**Interfaces produced:**
- `PUT /api/manufacturers/me` `{ name, country? }`; `PUT|DELETE /api/models/{id}` `{ name, type }`; `PUT|DELETE /api/models/{modelId}/variants/{id}` `{ name, price }`
- `IVehicleModelRepository.NameExistsAsync(Guid manufacturerId, string name, int? exceptModelId = null)`, `CountVariantsAsync(int modelId)`; `IVehicleVariantRepository.CountVehiclesAsync(int variantId)`

**Owns:** `@BR-platform-ui-001`, `@BR-platform-ui-003`, `@BR-platform-ui-004`, `@BR-platform-ui-005`, `@BR-platform-ui-006`, `@BR-platform-ui-010` | `@ADR-platform-ui-005`

- [x] **Step 1:** Write failing integration tests, one per behaviour:
  - rename and retype a model → `GET api/models` shows both changes; "atlas" → "Atlas" on the same model → 200; another own model's name in other letter case → 400, message contains `already exists`; the name of a deleted model can be created again
  - delete a model with 2 variants → 400 `Model has 2 variants and can't be deleted` (1 → `1 variant`); after deleting its variants → 200 and gone from the list
  - variant price 25,000 → 27,000: a buy request before keeps 25,000, one after costs 27,000; price 0 → 400
  - delete a variant whose only vehicle was bought by an agency → 400 `Variant has 1 vehicle and can't be deleted`; whose only vehicle was deleted → 200
  - a variant id under the wrong model id → 400 `Variant not found`
  - another manufacturer updates or deletes the model and the variant → 400 and nothing changed
  - profile: changed name and country are returned by `GET me`; before a profile exists → 400 `Manufacturer profile not found. Create it first`; name of 1 character → 400
  - a vehicle bought by an agency can't be changed or deleted (exists already: annotate that test, or add it when missing)
- [x] **Step 2:** `dotnet test tests/IntegrationTests --filter FullyQualifiedName~ManufacturerTests` → the new tests fail with 404/405
- [x] **Step 3:** Implement. Same validation attributes and messages as the create commands. Handlers follow `UpdateVehicleCommand` (not found, then ownership `Unauthorized to change this model`, then rules, then save). Delete with `DeleteAsync`: `AuditableDbContext` turns it into a soft delete. The refusal is the shape below; the check is a plain read before the save (ADR 005):

```csharp
var variants = await _modelRepository.CountVariantsAsync(model.Id);
if (variants > 0)
{
    return Result.Fail($"Model has {variants} {(variants == 1 ? "variant" : "variants")} and can't be deleted");
}
```

- [x] **Step 4:** The same command passes, and `dotnet test tests/Manufacturer.Application.Tests` stays green
- [x] **Step 5:** Commit `feat(manufacturer): edit and delete models, variants and the profile`

### Task 2: Agency customers and paged orders

**Files:**
- Create in `src/Services/Agency/Agency.Application/Commands/`: `UpdateAgencyProfileCommand.cs`, `UpdateCustomerCommand.cs`, `DeleteCustomerCommand.cs`
- Modify: `Queries/AgencyQueries.cs`, `Agency.Application/Dtos/Dtos.cs`, `Agency.Domain/Repositories/Repositories.cs`, `Agency.Infrastructure/Repositories/Repositories.cs`, `Controllers/{Agencies,Customers,Inventory}Controller.cs`, `src/Services/Sales/Sales.Api/Controllers/OrdersController.cs`
- Test: `tests/IntegrationTests/AgencyTests.cs`, `tests/IntegrationTests/SalesTests.cs`

**Interfaces produced:**
- `PUT /api/agencies/me` `{ name, address? }`; `PUT|DELETE /api/customers/{id}` `{ fullName, email?, phoneNumber? }`
- `GET /api/customers?ids=1&ids=2`, `GET /api/inventory?ids=1&ids=2` (with the usual paging; more than 100 ids → 400)
- `GET /api/orders?status=&pageNumber=1&pageSize=10` → `PagedResult<Order>`, newest first
- `IVehicleTransactionRepository.CustomerHasSalesAsync(int customerId)`

**Owns:** `@BR-platform-ui-002`, `@BR-platform-ui-007`, `@BR-platform-ui-008`, `@BR-platform-ui-011`, `@BR-platform-ui-015` | `@ADR-platform-ui-003`, `@ADR-platform-ui-006`

- [x] **Step 1:** Write failing tests:
  - correct a customer's three fields → returned by the list; saving unchanged → 200; empty name or invalid email → 400
  - another agency updates or deletes the customer → 400 `Customer not found`, nothing changed (use two agencies; cover both shards if the existing tests do)
  - customer without purchases → deleted, gone from the list; with a sale → 400 `Customer has purchases and can't be deleted`; with only a declined order → deleted, and `GET api/orders` still returns the order with its `customerId`
  - profile change; before a profile exists → 400 `Agency profile not found. Create it first`
  - `ids` returns exactly those customers or vehicles, never another agency's
  - 12 orders: page 1 has 10 newest first, page 2 has 2, `totalCount` 12; `status=Failed` filters; `pageSize=101` → 400; another agency's orders are not included (insert orders through `SalesDbContext` when placing them would be slow)
  - adapt the existing `GetAsync<List<Order>>("api/orders")` to `PagedResult<Order>`
- [x] **Step 2:** `dotnet test tests/IntegrationTests --filter "FullyQualifiedName~AgencyTests|FullyQualifiedName~SalesTests"` → new tests fail
- [x] **Step 3:** Implement with the same validation as the create commands. Ownership comes from the agency query filter (not found). Leave `POST /api/inventory/{id}/sell` as it is and annotate it with `@ADR-platform-ui-006`
- [x] **Step 4:** The same command passes. `grep -rn "api/orders" tests/LoadTests` finds nothing that relied on the old list
- [x] **Step 5:** Keep the current Lab page working: `getOrders()` in `src/Frontend/src/app/core/api.service.ts` asks for `pageSize=20` and returns `items`. Check with `npx ng build` in `src/Frontend`
- [x] **Step 6:** Commit `feat(agency): edit and delete customers, page orders`

### Task 3: [UI] One account per area, and the shared parts

Screens: the area header with account menu, log in and register, top bar and section navigation from the tech-design's "UI design".

**Files:**
- Create: `src/Frontend/src/app/core/accounts.ts` + `accounts.spec.ts`, `shared/paged-list.ts` + `paged-list.spec.ts`, `shared/{area,account-menu,sign-in,dialog,confirm,picker,toasts}.ts`, `pages/{manufacturer,agency,lab}/routes.ts` or child routes in `app.routes.ts`
- Modify: `core/{session.service,api.service,interceptors,models}.ts`, `app.{ts,html,css,config.ts,routes.ts}`, `styles.css`, `package.json` (only `"test": "node --test \"src/**/*.spec.ts\""`), `tsconfig.spec.json` if it blocks that
- Delete: `pages/account/**` (move its demo data and service addresses to a plain Lab section so nothing is lost), `shared/role-guard.ts`

**Interfaces produced:**

```ts
// core/accounts.ts — plain functions, no Angular, no relative runtime imports
export type Area = 'manufacturer' | 'agency' | 'labAdmin' | 'labAgency';
export const AREA_ROLE: Record<Area, AccountRole>; // Manufacturer, Agency, Admin, Agency
export interface StoredAccounts { sessions: Session[]; selected: Partial<Record<Area, string>>; }
export function readStored(raw: unknown): StoredAccounts;          // also the old { sessions, active }
export function addSession(s: StoredAccounts, session: Session, area?: Area): StoredAccounts;
export function select(s: StoredAccounts, area: Area, username: string): StoredAccounts;
export function forget(s: StoredAccounts, username: string): StoredAccounts;
export function selectedSession(s: StoredAccounts, area: Area): Session | null;

// core/session.service.ts
selected(area: Area): Session | null;   // reads a signal
accounts(role: AccountRole): Session[];
add(username: string, login: LoginResponse, area?: Area): void;
select(area: Area, username: string): void;  remove(username: string): void;  isExpired(s: Session): boolean;

// core/api.service.ts
class ApiFactory { for(token: string | null): ApiService }   // root
function provideApi(area: Area): Provider;                   // ApiService bound to the area's account when created
// new calls: updateManufacturer, updateModel, deleteModel, updateVariant, deleteVariant,
// updateAgency, updateCustomer, deleteCustomer; getOrders(query: PageQuery & { status? }) → PagedResult<OrderDto>;
// getCustomers/getInventory accept ids?: number[]

// shared/paged-list.ts
class PagedList<T, F extends object> {
  constructor(load: (q: F & { pageNumber: number; pageSize: number }) => Promise<PagedResult<T>>, filter: F, pageSize = 10);
  readonly page: Signal<PagedResult<T> | null>; readonly loading: Signal<boolean>; readonly error: Signal<unknown>;
  readonly filter: WritableSignal<F>;
  go(pageNumber: number): Promise<void>; setFilter(patch: Partial<F>): Promise<void>; reload(): Promise<void>;
}
```

**Owns:** `@BR-platform-ui-017`, `@BR-platform-ui-018`, `@BR-platform-ui-019`, `@BR-platform-ui-020`, `@BR-platform-ui-021`, `@BR-platform-ui-022` | `@ADR-platform-ui-001`, `@ADR-platform-ui-002`, `@ADR-platform-ui-007`

- [ ] **Step 1:** Failing tests for `accounts.ts`: choosing in one area leaves the others; adding with an area chooses it there and also in areas of the same role without a choice; adding never replaces a choice elsewhere; logging in again to the same username refreshes the token and keeps choices; an account of another role can't be chosen; forgetting clears it everywhere and chooses nothing else; the old format keeps its accounts and uses `active` where the role fits; broken input gives an empty state. For `paged-list.ts`: a slow first answer never replaces a later one; a new filter starts at page 1; reload on an emptied last page goes one page back; a failure sets `error` and keeps the old rows; a success clears the error
- [ ] **Step 2:** `npm test` in `src/Frontend` → fails, modules missing
- [ ] **Step 3:** Implement both, tests green. Node only strips types: use `import type` for types, no constructor parameter properties, no enums or decorators in these two files. Specs import with `.ts`, so `tsconfig.spec.json` needs `allowImportingTsExtensions` and `noEmit`
- [ ] **Step 4:** Session and API: `toParams` repeats a parameter for each array item (`ids=1&ids=2`). `SessionService` reads storage again before every write (ADR 002). `ApiService` sends the token it was made with; remove `authInterceptor`, keep the request log. Login and register use a client without a token
- [ ] **Step 5:** `app-area` (inputs `area`, `title`): header with company or area name and account menu; no account or an expired one → sign-in with "Log in" and "Register" (admin: only "Log in") and the reason; otherwise its content, rebuilt when username or token changes (`@for (key of [key()]; track key)`), with `provideApi(area)` on the component inside so every section below it gets that client. The content is a `<router-outlet>` (or, in the Lab, a component) placed inside that keyed inner component, never `<ng-content>`: projected content is created by the parent, so it would neither see the client nor be rebuilt
- [ ] **Step 6:** Shell: top bar with Manufacturer, Agency, Lab and the "Request log" toggle (off by default, choice remembered); section navigation; `/` opens Manufacturer, unknown and old `/account` addresses too. The existing pages keep working inside the new areas with these edits only: remove `app-role-guard` and every use of `session.active()`, load on creation instead of in an effect; the Lab page is split into its admin part, load tests (both `labAdmin`) and sale experiment (`labAgency`), each in its own `app-area`; the sale experiment reads `(await getOrders({ pageSize: 20 })).items`; demo data uses `ApiFactory.for(token)` with the new accounts' own tokens, because there is no active account any more
- [ ] **Step 7:** `dialog` (native `<dialog>`: focus, Escape, title, closing refused while busy), `confirm`, `picker` (type to search, arrow keys and Enter, async source, 300 ms wait, shows the chosen label), `toasts` (`role="status"`)
- [ ] **Step 8:** `npm test` and `npx ng build` pass without warnings. Commit `feat(frontend): one account per area`

### Task 4: [UI] Manufacturer platform

Screens: Manufacturer Vehicles, Models, Buy requests, Company.

**Files:** create `src/Frontend/src/app/pages/manufacturer/{workspace,vehicles,models,buy-requests,company}.ts` (template files beside them when longer than about 60 lines); delete the old `manufacturer.{ts,html}`; modify routes and `styles.css`

**Consumes:** everything Task 3 produces; the API calls of Task 1.

**Owns:** `@BR-platform-ui-009`, `@BR-platform-ui-025` | `@ADR-platform-ui-008`

- [ ] **Step 1:** Workspace: loads the profile; no profile → only the form to create it; then the section navigation. A failed load says so and offers to try again
- [ ] **Step 2:** Vehicles: columns VIN, model and variant, color, status, sold on, actions. Filters: VIN, variant (picker), status. "Add vehicle" and "Edit" in a dialog, VIN typed by hand with its rule as a hint. Sold: no actions. Deleting asks first and names the VIN
- [ ] **Step 3:** Models: search and paging in the browser (ADR 008), a row opens its variants with price and available count; add, edit, delete for both; a refused delete shows the service's reason in the confirmation
- [ ] **Step 4:** Buy requests: number, date, agency (short id with the full one on hover), vehicles, total, status; a row opens its vehicles with prices at the time. No edit or delete
- [ ] **Step 5:** Company: facts and "Edit"
- [ ] **Step 6:** Loading, empty, no match and failed each have their own text. `npm test`, `npx ng build`. Commit `feat(frontend): manufacturer platform`

### Task 5: [UI] Agency platform

Screens: Agency Inventory, Buy vehicles, Customers, Orders, Transactions, Company.

**Files:** create `src/Frontend/src/app/pages/agency/{workspace,inventory,buy,customers,orders,transactions,company}.ts`; delete the old `agency.{ts,html}`; modify routes and `styles.css`

**Consumes:** Task 3; the API calls of Task 2; `createOrder` of Sales; the catalog of Manufacturer. Follow the structure of `pages/manufacturer`.

**Owns:** `@BR-platform-ui-012`, `@BR-platform-ui-013`, `@BR-platform-ui-014`, `@BR-platform-ui-016` | `@ADR-platform-ui-004`

- [ ] **Step 1:** Workspace and Company as in Manufacturer
- [ ] **Step 2:** Inventory: VIN, vehicle, manufacturer, bought for, sold for, status, action. "Sell" only for vehicles in stock: dialog with customer (picker that searches the service) and price, starting at the purchase price. It calls `createOrder`. `status !== 'Completed'` → error with `failureReason`, and the list reloads either way. One order per press, the dialog can't be closed while it runs
- [ ] **Step 3:** Buy vehicles: catalog with search and type; "Buy" opens a dialog with quantity (1 to the smaller of 100 and what is available) and the total; the success message gives the amount really paid
- [ ] **Step 4:** Customers: name, email, phone, added on; add, edit, delete
- [ ] **Step 5:** Orders: number, vehicle, customer, amount, status with failure reason, date; status filter. Names come from `getInventory({ ids })` and `getCustomers({ ids })` for the page; missing → `Customer #12`. If the names can't be loaded the orders still show. No edit or delete
- [ ] **Step 6:** Transactions: type filter; no edit or delete
- [ ] **Step 7:** Texts as in Task 4. `npm test`, `npx ng build`. Commit `feat(frontend): agency platform`

### Task 6: [UI] Lab and documents

Screens: Lab Demo data, Sync and payments, Load tests, Sale across services, Service addresses.

**Files:** `src/Frontend/src/app/pages/lab/**`, routes, `styles.css`, `src/Frontend/README.md`, `README.md`, `docs/technical/known-problems.md`

**Owns:** `@BR-platform-ui-023`, `@BR-platform-ui-024`

- [ ] **Step 1:** One component per section, each under the account it needs: admin for mock vehicles, sync, payments and load tests; agency for import by vehicle id and the sale experiment; none for making a demo pair and the service addresses. The two accounts are chosen independently
- [ ] **Step 2:** Making a demo pair uses `ApiFactory.for(token)` with the new accounts' own tokens, lists each finished step, and adds both accounts (areas without a choice start using them)
- [ ] **Step 3:** Sale experiment: uses the paged orders; otherwise as today. Polling only while its section is visible and the browser window isn't hidden
- [ ] **Step 4:** `randomVin` is only imported by the Lab: `grep -rn randomVin src/Frontend/src/app/pages/{manufacturer,agency}` finds nothing
- [ ] **Step 5:** Known problems, next numbers, with how to see them: a vehicle added while its variant is being deleted vanishes from the lists but keeps its VIN, and two models can end up with the same name; a customer deleted during a sale is charged and the order fails; two windows editing one record, the last save wins; a renamed manufacturer or model keeps its old name in an agency's stock until the next import. Update "How to see it" of problems 1, 2 and 7 where the screens moved
- [ ] **Step 6:** READMEs describe the new areas. `npm test`, `npx ng build`. Commit `feat(frontend): lab for demo data and simulations`

## After all tasks

Whole-branch review, then a check of the running app as in the tech-design's test strategy.
