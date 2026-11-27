# SupaDupa API tester (Angular)

A small Angular 22 UI for clicking through the Identity, Manufacturer and Agency APIs by hand.

```bash
npm install
npm start            # http://localhost:4200
```

The services have to be running. Either `docker compose up --build -d` from the repository root, or
`dotnet run --launch-profile http` for each API. The dev server proxies `/svc/identity`, `/svc/manufacturer`
and `/svc/agency` to `http://localhost:5101`, `5102` and `5103` (see `proxy.conf.json`), so the browser
never deals with CORS or the dev certificate.

## Pages

- **Account**: register, log in, and **Seed demo data**. The seed creates a manufacturer and an agency, both
  profiles, a model with a variant, three vehicles and a customer, all with the password `Password@1`. Every
  account you log in with is kept, and the header dropdown switches the active one (its JWT goes on every
  request). The **Service URLs** setting points the UI at other addresses, e.g. `https://localhost:7102`
  when a service runs with the `https` profile (that profile redirects plain-HTTP calls to HTTPS).
- **Manufacturer**: profile, models and variants (with available counts), vehicles (create, filter, edit,
  delete) and the buy requests agencies have sent.
- **Agency**: profile, the Manufacturer catalog with import by variant + quantity or by vehicle ids,
  inventory with sell-to-customer, customers and transactions.
- **Request log** (right panel): every call with its status, timing, and request/response JSON.

## Layout

```
src/app/
├── core/       api.service.ts (one method per endpoint), models.ts, interceptors (JWT + request log),
│               session.service.ts (saved accounts), config.service.ts (base URLs)
├── shared/     action.ts (busy/error/success state), status, pager, role guard, request log panel
└── pages/      account, manufacturer, agency
```

`npm run build` produces a production build in `dist/supadupa-ui`.
