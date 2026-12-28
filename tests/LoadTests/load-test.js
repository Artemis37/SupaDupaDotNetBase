// The load test the Lab page starts (service LoadTest): stress.js at a fixed rate, with its result as one line of
// JSON on stdout. Not meant for a terminal: use `k6 run stress.js` there.
//
// @BR-admin-load-test-016 — stress.js calls Identity, Manufacturer and Agency only.

import { options as base } from './stress.js';

export { setup, default } from './stress.js';

const KIND = /^http_req_duration\{endpoint:(.+)\}$/;
const KINDS = Object.keys(base.thresholds).map((name) => KIND.exec(name)).filter(Boolean).map((match) => match[1]);

// Only successful requests: a refused connection fails in about 0 ms and would make a broken API look fast.
const responseTime = (kind) => `http_req_duration{endpoint:${kind},expected_response:true}`;

export const options = {
  ...base,
  thresholds: {
    ...base.thresholds,
    // k6 only keeps numbers per tag for tags named in a threshold. These always pass.
    'http_reqs{scenario:stress}': ['count>=0'],
    ...Object.fromEntries(KINDS.map((kind) => [responseTime(kind), ['p(95)>=0']])),
  },
  summaryTrendStats: [...base.summaryTrendStats, 'count'],
};

export function handleSummary(data) {
  const values = (name) => data.metrics[name]?.values ?? {};

  const result = {
    // {scenario:stress} leaves out the requests that create the accounts.
    sent: values('http_reqs{scenario:stress}').count ?? 0,
    failed: values('http_req_failed{scenario:stress}').passes ?? 0,
    droppedIterations: values('dropped_iterations').count ?? 0,
    responseTimes: KINDS.map((kind) => {
      const times = values(responseTime(kind));
      return times.count > 0 ? { kind, p95Ms: times['p(95)'], p99Ms: times['p(99)'] } : { kind, p95Ms: null, p99Ms: null };
    }),
  };

  return { stdout: `${JSON.stringify(result)}\n` };
}
