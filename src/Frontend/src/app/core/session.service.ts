import { computed, Injectable, signal } from '@angular/core';
import * as stored from './accounts';
import { Area, Session, StoredAccounts } from './accounts';
import { AccountRole, LoginResponse } from './models';
import { readJson, writeJson } from './storage';

const STORAGE_KEY = 'supadupa.sessions';

/** Every account logged in with in this browser, and the one each area works with. */
@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly state = signal(stored.readStored(readJson<unknown>(STORAGE_KEY, null)));
  /** Tokens a service has refused, whatever their date says. */
  private readonly refused = signal<ReadonlySet<string>>(new Set());

  private readonly wipeCount = signal(0);
  /** Goes up with every wipe in this window. */
  readonly wipes = this.wipeCount.asReadonly();

  private readonly byArea: Record<Area, () => Session | null> = {
    manufacturer: computed(() => stored.selectedSession(this.state(), 'manufacturer')),
    agency: computed(() => stored.selectedSession(this.state(), 'agency')),
    labAdmin: computed(() => stored.selectedSession(this.state(), 'labAdmin')),
    labAgency: computed(() => stored.selectedSession(this.state(), 'labAgency')),
  };

  selected(area: Area): Session | null {
    return this.byArea[area]();
  }

  accounts(role: AccountRole): Session[] {
    return this.state().sessions.filter((s) => s.role === role);
  }

  /** An account of any role with a login that still works. */
  anyValid(): Session | null {
    return stored.firstSession(this.state(), (session) => !this.isExpired(session));
  }

  /** Adds or refreshes a login. `area` uses it right away, and so do areas of its role without an account. */
  add(username: string, login: LoginResponse, area?: Area): void {
    const session: Session = {
      username: username.trim().toLowerCase(),
      role: login.role,
      tenantId: login.tenantId,
      token: login.token,
      expiresAt: login.expiresAt,
    };
    this.change((s) => stored.addSession(s, session, area));
  }

  select(area: Area, username: string): void {
    this.change((s) => stored.select(s, area, username));
  }

  remove(username: string): void {
    this.change((s) => stored.forget(s, username));
  }

  // @BR-main-control-006
  /**
   * After a wipe. Admins stay logged in: the one from the settings still exists, and the login of one from the database
   * works until it expires, which the wipe itself needs for the services after Identity.
   */
  forgetWiped(): void {
    this.change((s) => stored.keepRole(s, 'Admin'));
    this.wipeCount.update((count) => count + 1);
  }

  isExpired(session: Session): boolean {
    return this.refused().has(session.token) || new Date(session.expiresAt).getTime() <= Date.now();
  }

  /** Called when a service answers 401 to this token, so that its area asks to log in again. */
  refuse(token: string): void {
    this.refused.update((tokens) => new Set(tokens).add(token));
  }

  // @ADR-platform-ui-002
  /** Storage is read first, because another window may have added or forgotten accounts. */
  private change(apply: (s: StoredAccounts) => StoredAccounts): void {
    const own = this.state();
    const latest = stored.readStored(readJson<unknown>(STORAGE_KEY, own));
    writeJson(STORAGE_KEY, apply(latest));
    this.state.set(apply(stored.withChoicesOf(latest, own)));
  }
}
