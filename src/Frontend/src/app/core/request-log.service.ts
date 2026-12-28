import { HttpContextToken } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';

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

/** Every HTTP call the UI makes, newest first, for the request log panel. */
/** Set on calls that repeat by themselves (polling), so they don't fill the request log. */
export const SKIP_REQUEST_LOG = new HttpContextToken<boolean>(() => false);

@Injectable({ providedIn: 'root' })
export class RequestLogService {
  private nextId = 1;
  readonly entries = signal<RequestLogEntry[]>([]);

  add(entry: Omit<RequestLogEntry, 'id'>): void {
    this.entries.update((list) => [{ ...entry, id: this.nextId++ }, ...list].slice(0, MAX_ENTRIES));
  }

  clear(): void {
    this.entries.set([]);
  }
}
