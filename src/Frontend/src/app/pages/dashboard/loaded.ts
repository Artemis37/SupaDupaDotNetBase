import { signal } from '@angular/core';

/** The answer to the latest question, and nothing else: no older answer while it waits or after it failed. */
export class Loaded<T> {
  readonly value = signal<T | null>(null);
  readonly error = signal<unknown>(null);
  readonly loading = signal(false);

  private latest = 0;

  /** Never rejects. */
  async load(ask: () => Promise<T>): Promise<void> {
    const question = ++this.latest;
    this.value.set(null);
    this.error.set(null);
    this.loading.set(true);
    try {
      const value = await ask();
      if (question === this.latest) this.value.set(value);
    } catch (error) {
      // @BR-dashboard-011
      if (question === this.latest) this.error.set(error);
    } finally {
      if (question === this.latest) this.loading.set(false);
    }
  }
}
