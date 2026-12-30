import { signal } from '@angular/core';
import type { DestroyRef } from '@angular/core';

/**
 * The state of a service, asked for now and then every `everyMs`: only as long as its section is open
 * and the browser window is visible, and never twice at the same time.
 */
export class Polled<T> {
  readonly value = signal<T | null>(null);
  /** Why the last call failed. `value` is then the answer before it. */
  readonly error = signal<unknown>(null);

  private readonly load: () => Promise<T>;
  private latest = 0;
  private loading = false;

  constructor(load: () => Promise<T>, everyMs: number, section: Pick<DestroyRef, 'onDestroy'>) {
    this.load = load;
    void this.refresh();
    const timer = setInterval(() => {
      if (!document.hidden && !this.loading) void this.refresh();
    }, everyMs);
    section.onDestroy(() => clearInterval(timer));
  }

  /** Asks right away, for example after a change. Never rejects. */
  async refresh(): Promise<void> {
    const request = ++this.latest;
    this.loading = true;
    try {
      const value = await this.load();
      if (request !== this.latest) return;
      this.value.set(value);
      this.error.set(null);
    } catch (error) {
      if (request === this.latest) this.error.set(error);
    } finally {
      if (request === this.latest) this.loading = false;
    }
  }
}
