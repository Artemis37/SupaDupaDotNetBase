import { computed, Injectable, signal } from '@angular/core';
import { AccountRole, LoginResponse } from './models';
import { readJson, writeJson } from './storage';

export interface Session {
  username: string;
  role: AccountRole;
  tenantId: string;
  token: string;
  expiresAt: string;
}

interface StoredSessions {
  sessions: Session[];
  active: string | null;
}

const STORAGE_KEY = 'supadupa.sessions';

/**
 * Keeps every account you've logged in with, so you can switch between a manufacturer
 * and an agency without logging in again. The active session's token goes on every request.
 */
@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly state = signal<StoredSessions>(readJson<StoredSessions>(STORAGE_KEY, { sessions: [], active: null }));

  readonly sessions = computed(() => this.state().sessions);
  readonly active = computed(() => {
    const { sessions, active } = this.state();
    return sessions.find((s) => s.username === active) ?? null;
  });

  add(username: string, login: LoginResponse): void {
    const session: Session = {
      username: username.trim().toLowerCase(),
      role: login.role,
      tenantId: login.tenantId,
      token: login.token,
      expiresAt: login.expiresAt,
    };
    const others = this.state().sessions.filter((s) => s.username !== session.username);
    this.update({ sessions: [...others, session], active: session.username });
  }

  activate(username: string | null): void {
    this.update({ ...this.state(), active: username });
  }

  remove(username: string): void {
    const { sessions, active } = this.state();
    this.update({
      sessions: sessions.filter((s) => s.username !== username),
      active: active === username ? null : active,
    });
  }

  isExpired(session: Session): boolean {
    return new Date(session.expiresAt).getTime() <= Date.now();
  }

  private update(next: StoredSessions): void {
    this.state.set(next);
    writeJson(STORAGE_KEY, next);
  }
}
