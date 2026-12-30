// The period the sales are about. Plain functions, so Node can test them. All of it is in UTC, like the services count.

/** A month (1 to 12) of a year, a whole year, or all time when both are null. */
export type Period = { year: number | null; month: number | null };

// @ADR-dashboard-007
const YEARS_OFFERED = 10;
export const MONTH_NAMES = [
  'January', 'February', 'March', 'April', 'May', 'June',
  'July', 'August', 'September', 'October', 'November', 'December',
];

export function currentMonth(now: Date): Period {
  return { year: now.getUTCFullYear(), month: now.getUTCMonth() + 1 };
}

/** This year first. */
export function years(now: Date): number[] {
  return Array.from({ length: YEARS_OFFERED }, (_, i) => now.getUTCFullYear() - i);
}

// @BR-dashboard-006
/** The months of a year that have begun. None for all time. */
export function months(year: number | null, now: Date): number[] {
  if (year === null) return [];
  const length = year === now.getUTCFullYear() ? now.getUTCMonth() + 1 : 12;
  return Array.from({ length }, (_, i) => i + 1);
}

/** Another year with the same month, or the whole year when that month hasn't begun. */
export function withYear(period: Period, year: number | null, now: Date): Period {
  const { month } = period;
  return { year, month: month !== null && months(year, now).includes(month) ? month : null };
}

export function describePeriod({ year, month }: Period): string {
  if (year === null) return 'All time';
  return month === null ? `${year}` : `${MONTH_NAMES[month - 1]} ${year}`;
}
