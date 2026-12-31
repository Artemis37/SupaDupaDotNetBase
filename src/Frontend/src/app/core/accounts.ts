// The accounts kept in the browser, and which one each area uses. Plain functions, so Node can test them.
import type { AccountRole } from './models';

export interface Session {
  username: string;
  role: AccountRole;
  tenantId: string;
  token: string;
  expiresAt: string;
}

/** A part of the app that works with one account at a time. The Lab has two. */
export type Area = 'manufacturer' | 'agency' | 'labAdmin' | 'labAgency';

// @BR-platform-ui-018 @BR-platform-ui-019
export const AREA_ROLE: Record<Area, AccountRole> = {
  manufacturer: 'Manufacturer',
  agency: 'Agency',
  labAdmin: 'Admin',
  labAgency: 'Agency',
};

const AREAS = Object.keys(AREA_ROLE) as Area[];
const ROLES = Object.values(AREA_ROLE);

export interface StoredAccounts {
  sessions: Session[];
  selected: Partial<Record<Area, string>>;
}

/** Reads what was in storage. Also the older { sessions, active }, which had one account for the whole app. */
export function readStored(raw: unknown): StoredAccounts {
  const stored = isObject(raw) ? raw : {};
  const sessions = Array.isArray(stored['sessions']) ? stored['sessions'].filter(isSession) : [];
  const active = stored['active'];
  const selected = isObject(stored['selected'])
    ? stored['selected']
    : Object.fromEntries(AREAS.map((area) => [area, active]));
  return { sessions, selected: fitting(sessions, selected) };
}

/** Adds an account or refreshes its login. Chooses it in `area`, and in areas of its role that have no choice yet. */
export function addSession(s: StoredAccounts, session: Session, area?: Area): StoredAccounts {
  const known = s.sessions.some((other) => other.username === session.username);
  const sessions = known
    ? s.sessions.map((other) => (other.username === session.username ? session : other))
    : [...s.sessions, session];

  const selected = fitting(sessions, s.selected);
  // @BR-platform-ui-021
  for (const other of AREAS) {
    if (AREA_ROLE[other] === session.role && (other === area || !selected[other])) selected[other] = session.username;
  }
  return { sessions, selected };
}

// @BR-platform-ui-017
export function select(s: StoredAccounts, area: Area, username: string): StoredAccounts {
  return fits(s.sessions, area, username) ? { ...s, selected: { ...s.selected, [area]: username } } : s;
}

// @BR-platform-ui-021
export function forget(s: StoredAccounts, username: string): StoredAccounts {
  const sessions = s.sessions.filter((session) => session.username !== username);
  return { sessions, selected: fitting(sessions, s.selected) };
}

// @BR-main-control-006
/** Forgets every account with another role. */
export function keepRole(s: StoredAccounts, role: AccountRole): StoredAccounts {
  const sessions = s.sessions.filter((session) => session.role === role);
  return { sessions, selected: fitting(sessions, s.selected) };
}

// @ADR-platform-ui-002
/** The accounts as another window left them, with the choices of this window. */
export function withChoicesOf(stored: StoredAccounts, own: StoredAccounts): StoredAccounts {
  return { sessions: stored.sessions, selected: fitting(stored.sessions, own.selected) };
}

export function selectedSession(s: StoredAccounts, area: Area): Session | null {
  return s.sessions.find((session) => session.username === s.selected[area]) ?? null;
}

// @BR-dashboard-001 @ADR-dashboard-006
/** The first account with a valid login, whatever its role. For figures that are the same for everyone. */
export function firstSession(s: StoredAccounts, isValid: (session: Session) => boolean): Session | null {
  return s.sessions.find(isValid) ?? null;
}

/** Keeps the choices that point to an account with the role of the area. */
function fitting(sessions: Session[], selected: Record<string, unknown>): Partial<Record<Area, string>> {
  return Object.fromEntries(AREAS.filter((area) => fits(sessions, area, selected[area])).map((area) => [area, selected[area]]));
}

// @BR-platform-ui-019
function fits(sessions: Session[], area: Area, username: unknown): boolean {
  return sessions.some((session) => session.username === username && session.role === AREA_ROLE[area]);
}

function isSession(value: unknown): value is Session {
  return (
    isObject(value) &&
    ['username', 'tenantId', 'token', 'expiresAt'].every((key) => typeof value[key] === 'string') &&
    ROLES.includes(value['role'] as AccountRole)
  );
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
