// Stress test for the Identity, Manufacturer and Agency APIs (k6).
//
// 1. Start the APIs with CPU/memory limits and rate limiting off (from the repo root):
//      docker compose -f docker/manufacturer/docker-compose.yml -f docker/manufacturer/docker-compose.loadtest.yml up -d
//      docker compose -f docker/agency/docker-compose.yml -f docker/agency/docker-compose.loadtest.yml up -d
//
// 2. Run it (from the repo root):
//      k6 run tests/LoadTests/stress.js
//      k6 run -e PEAK_VUS=400 -e STAGE=3m -e WRITE_RATIO=0.3 tests/LoadTests/stress.js
//
//    Live dashboard on http://localhost:5665 plus an HTML report at the end:
//      $env:K6_WEB_DASHBOARD="true"; $env:K6_WEB_DASHBOARD_EXPORT="tests/LoadTests/results/stress-report.html"; k6 run tests/LoadTests/stress.js
//
// Load profile (ramping virtual users, each stage STAGE long, ~12 min by default):
//   ramp to 25% of PEAK_VUS -> ramp to 50% -> hold -> ramp to 100% -> hold at peak -> ramp down (recovery)
// Look for the point where requests/s stops growing while p95/p99 latency keeps climbing: that is the
// capacity of the APIs under the limits in the docker-compose.loadtest.yml files.
//
// Options (-e NAME=value):
//   PEAK_VUS      peak virtual users                               (default 200)
//   STAGE         length of each stage                             (default 2m)
//   WRITE_RATIO   share of iterations that write instead of read   (default 0.2)
//   AGENCIES      agency accounts, spread over both Agency shards  (default 4)
//   THINK_MS      max random pause per iteration, in ms            (default 300, 0 with RATE)
//   RATE          constant-rate mode instead of the ramp: target HTTP requests per second
//   DURATION      how long constant-rate mode runs                  (default 24h; the LoadTest service sets it)
//   MAX_VUS       requests in flight in constant-rate mode          (default 2 x RATE, between 100 and 1000)
//   IDENTITY_URL / MANUFACTURER_URL / AGENCY_URL                   (default http://localhost:5101 / 5102 / 5103)
//
// Setup registers fresh accounts on every run (one manufacturer per brand in BRANDS, AGENCIES agencies), and the
// write flows add vehicles, imports, customers and sales to the databases. It needs rate limiting disabled:
// otherwise register/login allow only 5 attempts per 15 minutes per IP.
//
// Iteration mix:
//   reads  (1 - WRITE_RATIO): one random GET of agency inventory, transactions, customers, profile,
//                             manufacturer catalog, vehicles, models (with stock counts) or buy requests
//   writes (WRITE_RATIO):     40% create a customer
//                             30% manufacturer adds a vehicle -> agency imports it (Agency calls Manufacturer)
//                             30% the same, then the agency creates a customer and sells the vehicle

import http from 'k6/http';
import { check, fail, sleep } from 'k6';
import exec from 'k6/execution';

const IDENTITY = __ENV.IDENTITY_URL || 'http://localhost:5101';
const MANUFACTURER = __ENV.MANUFACTURER_URL || 'http://localhost:5102';
const AGENCY = __ENV.AGENCY_URL || 'http://localhost:5103';

const PEAK_VUS = parseInt(__ENV.PEAK_VUS || '200', 10);
const STAGE = __ENV.STAGE || '2m';
const WRITE_RATIO = parseFloat(__ENV.WRITE_RATIO || '0.2');
const AGENCY_COUNT = parseInt(__ENV.AGENCIES || '4', 10);
// Constant-rate mode: RATE = target HTTP requests per second, kept up for DURATION (load-test.js uses it).
const RATE = parseFloat(__ENV.RATE || '0');
const DURATION = __ENV.DURATION || '24h';
// In constant-rate mode a pause would only tie up virtual users, so it is off unless set.
const THINK_MS = parseInt(__ENV.THINK_MS || (RATE > 0 ? '0' : '300'), 10);
// Average HTTP requests per iteration: a read is 1 request; a write is 1 (customer), 2 (vehicle + import)
// or 4 (vehicle + import + customer + sale), picked 40% / 30% / 30%.
const REQUESTS_PER_ITERATION = 1 + WRITE_RATIO * (0.4 * 1 + 0.3 * 2 + 0.3 * 4 - 1);
// Iterations per minute that produce RATE requests per second.
const ITERATIONS_PER_MINUTE = Math.max(1, Math.round((RATE * 60) / REQUESTS_PER_ITERATION));
// Cap on requests in flight. When the API is slower than the rate needs, k6 runs out of free virtual users and
// counts the missed starts as dropped_iterations instead of opening ever more connections (tens of thousands
// of sockets exhaust Windows and crash k6).
const MAX_VUS = parseInt(__ENV.MAX_VUS || String(Math.min(1000, Math.max(100, Math.ceil(RATE * 2)))), 10);

const PASSWORD = 'Str0ng!Passw0rd';
// Real cars to seed. Each brand becomes one manufacturer account, since an account has only one manufacturer
// profile. Prices are rough, in USD.
const BRANDS = [
  {
    name: 'Audi', country: 'DE', models: [
      { name: 'A4', variant: '40 TFSI', price: 42000 },
      { name: 'Q5', variant: '45 TFSI quattro', price: 48000 },
      { name: 'e-tron GT', variant: 'quattro', price: 106000 },
    ],
  },
  {
    name: 'BMW', country: 'DE', models: [
      { name: '3 Series', variant: '330i', price: 45000 },
      { name: 'X5', variant: 'xDrive40i', price: 66000 },
      { name: 'i4', variant: 'eDrive40', price: 58000 },
    ],
  },
  {
    name: 'Mercedes-Benz', country: 'DE', models: [
      { name: 'C-Class', variant: 'C 300', price: 47000 },
      { name: 'GLC', variant: 'GLC 300 4MATIC', price: 50000 },
      { name: 'EQE', variant: 'EQE 350+', price: 75000 },
    ],
  },
  {
    name: 'Toyota', country: 'JP', models: [
      { name: 'Corolla', variant: 'LE', price: 22000 },
      { name: 'Camry', variant: 'SE', price: 30000 },
      { name: 'RAV4', variant: 'XLE', price: 31000 },
    ],
  },
  {
    name: 'Ford', country: 'US', models: [
      { name: 'Mustang', variant: 'GT', price: 43000 },
      { name: 'F-150', variant: 'XLT', price: 45000 },
      { name: 'Explorer', variant: 'Limited', price: 50000 },
    ],
  },
];
const COLORS = ['Red', 'Blue', 'Black', 'White', 'Silver'];
// VIN characters accepted by the Manufacturer API: digits and capitals except I, O, Q.
const VIN_ALPHABET = 'ABCDEFGHJKLMNPRSTUVWXYZ0123456789';

// Tag values used for per-endpoint latency in the summary.
const ENDPOINTS = [
  'inventory', 'transactions', 'customers', 'agency-me',
  'catalog', 'vehicles', 'models', 'buy-requests',
  'create-customer', 'create-vehicle', 'import', 'sell',
];

// Fixed request rate: k6 starts iterations on schedule whatever the response times, so a slow API shows up as
// rising latency and "dropped_iterations" (not enough free virtual users to keep the rate).
const constantRate = {
  stress: {
    executor: 'constant-arrival-rate',
    rate: ITERATIONS_PER_MINUTE,
    timeUnit: '1m',
    duration: DURATION,
    preAllocatedVUs: Math.min(MAX_VUS, Math.max(10, Math.ceil(RATE))),
    maxVUs: MAX_VUS,
  },
};

export const options = {
  scenarios: RATE > 0 ? constantRate : {
    stress: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: STAGE, target: Math.ceil(PEAK_VUS * 0.25) }, // warm up
        { duration: STAGE, target: Math.ceil(PEAK_VUS * 0.5) },  // normal load
        { duration: STAGE, target: Math.ceil(PEAK_VUS * 0.5) },  // hold
        { duration: STAGE, target: PEAK_VUS },                   // push to peak
        { duration: STAGE, target: PEAK_VUS },                   // hold at peak
        { duration: STAGE, target: 0 },                          // recovery
      ],
      gracefulRampDown: '30s',
    },
  },
  setupTimeout: '2m',
  // A stress test is expected to break limits at the top end; these mark where it happened.
  thresholds: {
    'http_req_failed{scenario:stress}': ['rate<0.01'],
    'http_req_duration{scenario:stress}': ['p(95)<1000', 'p(99)<2500'],
    'checks{scenario:stress}': ['rate>0.99'],
    // Listed so the summary shows p95 per endpoint.
    ...Object.fromEntries(ENDPOINTS.map((e) => [`http_req_duration{endpoint:${e}}`, ['p(95)<2000']])),
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

// ---------- setup: accounts, profiles and stock ----------

export function setup() {
  const runId = Date.now().toString(36);

  const manufacturers = BRANDS.map((brand, i) => createManufacturer(brand, `${runId}-${i}`));

  const agencyTokens = [];
  for (let i = 0; i < AGENCY_COUNT; i++) {
    const token = createAccount('Agency', `${runId}-${i}`);
    setupPost(`${AGENCY}/api/agencies`, { name: `K6 Agency ${runId}-${i}`, address: '1 Load Street' }, token, 'Create agency profile');
    agencyTokens.push(token);
  }

  return { manufacturers, agencyTokens };
}

/** Registers one brand with its models. Returns its token and variant ids: only that account can add vehicles of those variants. */
function createManufacturer(brand, suffix) {
  const token = createAccount('Manufacturer', suffix);
  setupPost(`${MANUFACTURER}/api/manufacturers`, { name: brand.name, country: brand.country }, token, `Create manufacturer ${brand.name}`);

  const variantIds = brand.models.map((model) => {
    const modelId = setupPost(`${MANUFACTURER}/api/models`, { name: model.name, type: 'Car' }, token, `Create model ${model.name}`);
    return setupPost(
      `${MANUFACTURER}/api/models/${modelId}/variants`,
      { name: model.variant, price: model.price },
      token,
      `Create variant ${model.variant}`);
  });

  return { token, variantIds };
}

function createAccount(role, suffix) {
  const username = `k6-${role.toLowerCase()}-${suffix}`;
  setupPost(`${IDENTITY}/api/auth/register`, { username, password: PASSWORD, confirmPassword: PASSWORD, role }, null, `Register ${username}`);
  return setupPost(`${IDENTITY}/api/auth/login`, { username, password: PASSWORD }, null, `Login ${username}`).token;
}

/** POST during setup: fails the whole run on any error and returns the response's `data`. */
function setupPost(url, body, token, what) {
  const res = http.post(url, JSON.stringify(body), { headers: headers(token), tags: { endpoint: 'setup', name: 'setup' } });
  if (res.status === 429) {
    fail(`${what}: 429 Too Many Requests. Start both stacks with their docker-compose.loadtest.yml (it disables rate limiting).`);
  }
  if (!isOk(res)) {
    fail(`${what} failed: ${res.status} ${res.body}`);
  }
  return res.json('data');
}

// ---------- test iterations ----------

const READS = [
  (d, agencyToken) => get(`${AGENCY}/api/inventory?status=InStock&pageSize=20`, agencyToken, 'inventory'),
  (d, agencyToken) => get(`${AGENCY}/api/transactions?pageSize=20`, agencyToken, 'transactions'),
  (d, agencyToken) => get(`${AGENCY}/api/customers?pageSize=20`, agencyToken, 'customers'),
  (d, agencyToken) => get(`${AGENCY}/api/agencies/me`, agencyToken, 'agency-me'),
  (d, agencyToken) => get(`${MANUFACTURER}/api/catalog?pageSize=20`, agencyToken, 'catalog'),
  (d) => get(`${MANUFACTURER}/api/vehicles?status=Available&pageSize=20`, pick(d.manufacturers).token, 'vehicles'),
  (d) => get(`${MANUFACTURER}/api/models`, pick(d.manufacturers).token, 'models'),
  (d) => get(`${MANUFACTURER}/api/buy-requests?pageSize=20`, pick(d.manufacturers).token, 'buy-requests'),
];

export default function (data) {
  // Each VU sticks to one agency, so the load is spread over the agencies (and their shards).
  const agencyToken = data.agencyTokens[(exec.vu.idInTest - 1) % data.agencyTokens.length];

  if (Math.random() < WRITE_RATIO) {
    write(data, agencyToken);
  } else {
    pick(READS)(data, agencyToken);
  }

  sleep((Math.random() * THINK_MS) / 1000);
}

function write(data, agencyToken) {
  const roll = Math.random();
  if (roll < 0.4) {
    createCustomer(agencyToken);
    return;
  }

  const importedVehicleId = restockAndImport(data, agencyToken);
  if (importedVehicleId && roll >= 0.7) {
    const customerId = createCustomer(agencyToken);
    if (customerId) {
      post(`${AGENCY}/api/inventory/${importedVehicleId}/sell`, agencyToken, { customerId, salePrice: 30000 }, 'sell');
    }
  }
}

/** A random manufacturer adds one vehicle and the agency imports exactly that vehicle. Returns the agency's imported vehicle id. */
function restockAndImport(data, agencyToken) {
  const manufacturer = pick(data.manufacturers);
  const vehicle = post(
    `${MANUFACTURER}/api/vehicles`,
    manufacturer.token,
    { variantId: pick(manufacturer.variantIds), vin: randomVin(), color: pick(COLORS) },
    'create-vehicle');
  if (!isOk(vehicle)) {
    return null;
  }

  const imported = post(`${AGENCY}/api/imports`, agencyToken, { vehicleIds: [vehicle.json('data')] }, 'import');
  return isOk(imported) ? imported.json('data.vehicles.0.id') : null;
}

function createCustomer(agencyToken) {
  const id = `${exec.vu.idInTest}-${exec.vu.iterationInScenario}-${Math.floor(Math.random() * 1e6)}`;
  const res = post(
    `${AGENCY}/api/customers`,
    agencyToken,
    { fullName: `K6 Customer ${id}`, email: `k6.${id}@example.com`, phoneNumber: '+1 555 0100' },
    'create-customer');
  return isOk(res) ? res.json('data') : null;
}

// ---------- helpers ----------

function get(url, token, endpoint) {
  const res = http.get(url, { headers: headers(token), tags: { endpoint, name: endpoint } });
  checkOk(res, endpoint);
  return res;
}

function post(url, token, body, endpoint) {
  const res = http.post(url, JSON.stringify(body), { headers: headers(token), tags: { endpoint, name: endpoint } });
  checkOk(res, endpoint);
  return res;
}

function checkOk(res, endpoint) {
  check(res, { [`${endpoint} is 2xx`]: isOk });
}

function isOk(res) {
  return res.status >= 200 && res.status < 300;
}

function headers(token) {
  const h = { 'Content-Type': 'application/json' };
  if (token) {
    h.Authorization = `Bearer ${token}`;
  }
  return h;
}

function pick(items) {
  return items[Math.floor(Math.random() * items.length)];
}

function randomVin() {
  let vin = 'K6';
  for (let i = 0; i < 15; i++) {
    vin += VIN_ALPHABET[Math.floor(Math.random() * VIN_ALPHABET.length)];
  }
  return vin;
}
