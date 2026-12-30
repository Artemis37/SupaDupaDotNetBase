import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { currentMonth, describePeriod, months, withYear, years } from './period.ts';

// 1 April 2026 at 03:00 in Hanoi. In UTC it is still March.
const now = new Date('2026-03-31T20:00:00Z');

describe('the period of the dashboard', () => {
  // @BR-dashboard-002 @BR-dashboard-007
  it('starts with the current month in UTC', () => {
    assert.deepEqual(currentMonth(now), { year: 2026, month: 3 });
  });

  // @BR-dashboard-006
  it('offers no month in the future', () => {
    assert.deepEqual(months(2026, now), [1, 2, 3]);
    assert.equal(months(2025, now).length, 12);
    assert.deepEqual(months(null, now), []);
  });

  // @ADR-dashboard-007
  it('offers this year and the 9 before', () => {
    assert.deepEqual([years(now)[0], years(now).at(-1), years(now).length], [2026, 2017, 10]);
  });

  it('keeps the month when the year changes', () => {
    assert.deepEqual(withYear({ year: 2026, month: 2 }, 2025, now), { year: 2025, month: 2 });
  });

  // @BR-dashboard-006
  it('takes the whole year when it does not have that month yet', () => {
    assert.deepEqual(withYear({ year: 2025, month: 11 }, 2026, now), { year: 2026, month: null });
  });

  it('has no month for all time', () => {
    assert.deepEqual(withYear({ year: 2025, month: 11 }, null, now), { year: null, month: null });
  });

  it('has a name', () => {
    assert.equal(describePeriod({ year: 2025, month: 11 }), 'November 2025');
    assert.equal(describePeriod({ year: 2025, month: null }), '2025');
    assert.equal(describePeriod({ year: null, month: null }), 'All time');
  });
});
