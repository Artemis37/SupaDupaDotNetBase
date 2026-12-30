import { HttpContextToken } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';
import { redact } from './redact';

export interface RequestLogEntry {
  id: number;
  time: Date;
  method: string;
  url: string;
  status: number;
  durationMs: number;
  requestBody: unknown;
  responseBody: unknown;
}

const MAX_ENTRIES = 100;

/** Set on calls that repeat by themselves (polling), so they don't fill the request log. */
export const SKIP_REQUEST_LOG = new HttpContextToken<boolean>(() => false);

/** The latest HTTP calls the UI made, newest first, for the request log panel. Without passwords and tokens. */
@Injectable({ providedIn: 'root' })
export class RequestLogService {
  private nextId = 1;
  readonly entries = signal<RequestLogEntry[]>([]);

  add(entry: Omit<RequestLogEntry, 'id'>): void {
    const safe = { ...entry, requestBody: redact(entry.requestBody), responseBody: redact(entry.responseBody) };
    this.entries.update((list) => [{ ...safe, id: this.nextId++ }, ...list].slice(0, MAX_ENTRIES));
  }

  clear(): void {
    this.entries.set([]);
  }
}
