# SupaDupa UI (Angular)

An Angular 22 app with four areas: a dashboard about all companies, a platform for manufacturers, a platform for agencies, and the
Lab, where the developer makes demo data, simulates behaviour and runs load tests.

```bash
npm install
npm start            # http://localhost:4200
npm test             # tests of the app's own logic (Node 22.18 or newer)
npm run build        # production build in dist/supadupa-ui
```

The services have to be running. Either the compose stacks in `docker/` (see the root README), or
`dotnet run --launch-profile http` for each API. The dev server sends `/svc/identity`, `/svc/manufacturer`, `/svc/agency`,
`/svc/sync`, `/svc/sales`, `/svc/payment` and `/svc/loadtest` to the ports 5101 to 5107 (see `proxy.conf.json`), so the browser
never deals with CORS or the dev certificate.

To begin with an empty database, open **Lab → Main control** and press **Make demo data**. It needs no login.
The Lab itself asks for the Lab password `Password@1` (`LAB_PASSWORD` in `src/app/pages/lab/lab-access.ts`). Identity checks the same one
for the admin accounts (`LabPassword` in its `appsettings.Development.json`), so change both together. It is in the code of the app, so
it is no protection on a public network.
To empty all databases again, press **Wipe all data** at the bottom of that page. It needs the admin login and the wipe password `Password@1`
(`WipePassword` in the `appsettings.Development.json` of each service, the same in all). The results of earlier load tests and the monitoring data stay.

## Areas

**Dashboard**, where the app starts. Every account sees the same figures:

| Part | What it shows |
|------|---------------|
| Sales | The 5 agencies and the 5 manufacturers that sold the most vehicles in a month, a year or all time, and the total of all. Months and years follow UTC |
| In stock now | The 5 agencies and the 5 manufacturers with the most vehicles they can still sell. Reserved vehicles don't count |

If a service doesn't answer, its figures are shown as unavailable and the others stay.

**Manufacturer**

| Section | What it does |
|---------|--------------|
| Vehicles | Search and filter; add, edit and delete. Sold vehicles can't be changed |
| Models | Search; a model opens to its variants; add, edit and delete both |
| Buy requests | What agencies bought; a request opens to its vehicles |
| Company | The profile |

**Agency**

| Section | What it does |
|---------|--------------|
| Inventory | Search and filter; sell a vehicle in stock, through the Sales and Payment services |
| Buy vehicles | The catalog of all manufacturers; buy a number of vehicles of one variant |
| Customers | Search; add, edit and delete |
| Orders | Every sale and whether it worked, with the reason if not |
| Transactions | Purchases and sales |
| Company | The profile |

A new account makes its profile first. Something that is still used can't be deleted, for example a model with variants.

**Lab**

| Section | What it does | Account |
|---------|--------------|---------|
| Main control | Make a manufacturer and an agency, both with the password `Password@1` | None |
| | List, add, edit and delete admin accounts | None |
| | Add mock vehicles | Admin |
| | Import vehicles by their ids | Agency |
| | Wipe all data of all services, with the wipe password | Admin |
| Sync and payments | Sync now, start or stop the schedule, and choose how the fake payment provider behaves | Admin |
| Load tests | Load-test mode, hardware limits, run a load test, and the latest results | Admin |
| Sale across services | Sell a vehicle, and compare what Sales and Payment each recorded | Agency |
| Service addresses | Call the services at other addresses, e.g. `https://localhost:7102` when a service runs with the `https` profile (it sends plain-HTTP calls on to HTTPS) | None |

There are two kinds of admin login: the one in the settings of the Identity service (`Admin`, by default `admin` with the password
`Admin@123`), and the admin accounts made in **Main control**, which lists both. A wipe deletes the second kind.

## Accounts

Each area remembers its own account, and the Lab has two: one admin and one agency. The Dashboard has none: it uses any account
whose login is still valid. The account menu at the top right of an area
changes, adds or forgets accounts. Accounts are kept in the browser (`localStorage`). Two windows see each other's choices only
after a reload.

**Request log** in the top bar shows every call with its status, time, and the JSON of the request and the response. Calls that the
Lab repeats by itself are left out.

## Layout

```
src/app/
├── core/       api.service.ts (one method per endpoint, one client per account), models.ts, accounts.ts and
│               session.service.ts (accounts, and the one of each area), config.service.ts (addresses), request log
├── shared/     area.ts (header, account menu, sign-in), sections, tables (paged-list.ts, list.ts), dialog, confirm, picker,
│               toasts, action.ts (busy/error/success), and the company profile of both platforms
└── pages/      dashboard; manufacturer, agency, lab: a routes.ts each, and a component per section
```

- A page gets its `ApiService` from its area. It keeps the account it was made with, and the page is made anew when the account changes.
- The classes for the pages are listed at the top of `src/styles.css`.
- `npm test` runs `*.spec.ts` with the test runner of Node, without extra packages. It covers plain logic, not components.
