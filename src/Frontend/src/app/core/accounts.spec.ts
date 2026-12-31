import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { addSession, firstSession, forget, keepRole, readStored, select, selectedSession, withChoicesOf } from './accounts.ts';
import type { Area, Session, StoredAccounts } from './accounts.ts';

const account = (username: string, role: Session['role'], token = `${username}-token`): Session => ({
  username,
  role,
  tenantId: `${username}-id`,
  token,
  expiresAt: '2030-01-01T00:00:00Z',
});

const toyota = account('toyota', 'Manufacturer');
const honda = account('honda', 'Manufacturer');
const hanoi = account('hanoi-cars', 'Agency');
const saigon = account('saigon-cars', 'Agency');
const admin = account('admin', 'Admin');

const empty: StoredAccounts = { sessions: [], selected: {} };
const all: StoredAccounts = {
  sessions: [toyota, honda, hanoi, saigon, admin],
  selected: { manufacturer: 'toyota', agency: 'hanoi-cars', labAdmin: 'admin', labAgency: 'hanoi-cars' },
};
const chosen = (state: StoredAccounts, area: Area) => selectedSession(state, area)?.username ?? null;

describe('choosing an account', () => {
  // @BR-platform-ui-017 @BR-platform-ui-018
  it('changes only the area it is chosen in', () => {
    const state = select(all, 'agency', 'saigon-cars');

    assert.deepEqual(state.selected, { ...all.selected, agency: 'saigon-cars' });
    assert.equal(all.selected.agency, 'hanoi-cars');
  });

  // @BR-platform-ui-019
  it('refuses an account of another role', () => {
    assert.deepEqual(select(all, 'manufacturer', 'hanoi-cars'), all);
    assert.deepEqual(select(all, 'labAdmin', 'toyota'), all);
  });

  it('refuses an account that is not logged in here', () => {
    assert.deepEqual(select(all, 'agency', 'nobody'), all);
  });
});

describe('adding an account', () => {
  // @BR-platform-ui-021
  it('chooses it in its area and in areas of the same role without a choice', () => {
    const state = addSession(empty, hanoi, 'agency');

    assert.deepEqual(state, { sessions: [hanoi], selected: { agency: 'hanoi-cars', labAgency: 'hanoi-cars' } });
  });

  // @BR-platform-ui-021
  it('never replaces a choice in another area', () => {
    const state = addSession(addSession(empty, hanoi, 'agency'), saigon, 'agency');

    assert.equal(chosen(state, 'agency'), 'saigon-cars');
    assert.equal(chosen(state, 'labAgency'), 'hanoi-cars');
  });

  // @BR-platform-ui-021
  it('without an area only fills the areas that have no choice', () => {
    const state = addSession(addSession(empty, hanoi, 'agency'), saigon);

    assert.equal(chosen(state, 'agency'), 'hanoi-cars');
    assert.equal(chosen(addSession(empty, saigon), 'agency'), 'saigon-cars');
  });

  // @BR-platform-ui-019
  it('does not choose it in an area that needs another role', () => {
    const state = addSession(empty, hanoi, 'manufacturer');

    assert.equal(chosen(state, 'manufacturer'), null);
    assert.equal(chosen(state, 'agency'), 'hanoi-cars');
  });

  it('refreshes the token of a known username and keeps every choice', () => {
    const state = addSession(all, account('hanoi-cars', 'Agency', 'new-token'), 'agency');

    assert.equal(state.sessions.length, all.sessions.length);
    assert.deepEqual(state.selected, all.selected);
    assert.equal(selectedSession(state, 'labAgency')?.token, 'new-token');
  });

  it('drops the choices of a username that comes back with another role', () => {
    const state = addSession(all, account('toyota', 'Agency'));

    assert.equal(chosen(state, 'manufacturer'), null);
    assert.equal(chosen(state, 'agency'), 'hanoi-cars');
  });
});

describe('forgetting an account', () => {
  // @BR-platform-ui-021
  it('clears it in every area and chooses nothing else', () => {
    const state = forget(all, 'hanoi-cars');

    assert.deepEqual(state.sessions, [toyota, honda, saigon, admin]);
    assert.deepEqual(state.selected, { manufacturer: 'toyota', labAdmin: 'admin' });
    assert.equal(selectedSession(state, 'agency'), null);
  });
});

describe('after a wipe', () => {
  // @BR-main-control-006
  it('keeps only the accounts of the given role, and their choices', () => {
    const state = keepRole(all, 'Admin');

    assert.deepEqual(state, { sessions: [admin], selected: { labAdmin: 'admin' } });
    assert.equal(all.sessions.length, 5);
  });
});

describe('two windows', () => {
  // @ADR-platform-ui-002
  it('uses the accounts from storage with the choices of this window', () => {
    const stored = select({ ...all, sessions: [...all.sessions, account('hue-cars', 'Agency')] }, 'agency', 'hue-cars');
    const state = withChoicesOf(stored, all);

    assert.deepEqual(state.sessions, stored.sessions);
    assert.deepEqual(state.selected, all.selected);
  });

  // @ADR-platform-ui-002
  it('gives up a choice the other window has forgotten', () => {
    const state = withChoicesOf(forget(all, 'hanoi-cars'), all);

    assert.deepEqual(state.selected, { manufacturer: 'toyota', labAdmin: 'admin' });
  });
});

describe('reading the stored accounts', () => {
  // @BR-platform-ui-017
  it('gives back what was written', () => {
    assert.deepEqual(readStored(JSON.parse(JSON.stringify(all))), all);
  });

  it('keeps the accounts of the old format and uses the active one where its role fits', () => {
    const state = readStored({ sessions: [toyota, hanoi, saigon], active: 'saigon-cars' });

    assert.deepEqual(state, {
      sessions: [toyota, hanoi, saigon],
      selected: { agency: 'saigon-cars', labAgency: 'saigon-cars' },
    });
    assert.deepEqual(readStored({ sessions: [toyota], active: null }), { sessions: [toyota], selected: {} });
  });

  it('ignores choices that do not fit', () => {
    const state = readStored({ sessions: [toyota], selected: { manufacturer: 'gone', agency: 'toyota', other: 'toyota' } });

    assert.deepEqual(state, { sessions: [toyota], selected: {} });
  });

  it('gives an empty state for broken input', () => {
    for (const raw of [null, undefined, 5, 'text', [], {}, { sessions: 'x' }, { sessions: null, selected: null }]) {
      assert.deepEqual(readStored(raw), empty);
    }
  });

  it('skips broken accounts and keeps the good ones', () => {
    const state = readStored({ sessions: [null, {}, { ...hanoi, role: 'Pirate' }, { ...saigon, token: 5 }, toyota], selected: null });

    assert.deepEqual(state, { sessions: [toyota], selected: {} });
  });
});

// @BR-dashboard-001 @ADR-dashboard-006
describe('an account for the dashboard', () => {
  it('is the first one with a valid login, whatever its role', () => {
    assert.equal(firstSession(all, () => true), toyota);
    assert.equal(firstSession(all, (s) => s.role !== 'Manufacturer'), hanoi);
    assert.equal(firstSession({ sessions: [admin], selected: {} }, () => true), admin);
  });

  it('is nobody when every login has expired', () => {
    assert.equal(firstSession(all, () => false), null);
  });
});
