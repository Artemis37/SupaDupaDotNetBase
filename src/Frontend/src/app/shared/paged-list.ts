import { signal } from '@angular/core';
import type { Signal, WritableSignal } from '@angular/core';
import type { PagedResult } from '../core/models';

type Load<T, F> = (query: F & { pageNumber: number; pageSize: number }) => Promise<PagedResult<T>>;

/**
 * What one table shows: the page, the filter, and whether it is loading or failed.
 * Nothing is loaded before the first `go`, `setFilter` or `reload`.
 */
export class PagedList<T, F extends object> {
  readonly page: Signal<PagedResult<T> | null>;
  readonly loading: Signal<boolean>;
  readonly error: Signal<unknown>;
  readonly filter: WritableSignal<F>;

  private readonly load: Load<T, F>;
  private readonly pageSize: number;
  private readonly state = {
    page: signal<PagedResult<T> | null>(null),
    loading: signal(false),
    error: signal<unknown>(null),
  };
  private pageNumber = 1;
  private latest = 0;

  constructor(load: Load<T, F>, filter: F, pageSize = 10) {
    this.load = load;
    this.pageSize = pageSize;
    this.filter = signal(filter);
    this.page = this.state.page.asReadonly();
    this.loading = this.state.loading.asReadonly();
    this.error = this.state.error.asReadonly();
  }

  /** Never rejects: a failure is in `error`, and the rows stay as they were. */
  async go(pageNumber: number): Promise<void> {
    const request = ++this.latest;
    this.pageNumber = pageNumber;
    this.state.loading.set(true);
    try {
      const page = await this.load({ ...this.filter(), pageNumber, pageSize: this.pageSize });
      if (request !== this.latest) return;
      if (page.items.length === 0 && pageNumber > 1) {
        // The last rows of this page are gone.
        return await this.go(Math.max(1, Math.min(pageNumber - 1, page.totalPages)));
      }
      this.state.page.set(page);
      this.state.error.set(null);
    } catch (error) {
      if (request === this.latest) this.state.error.set(error);
    } finally {
      if (request === this.latest) this.state.loading.set(false);
    }
  }

  setFilter(patch: Partial<F>): Promise<void> {
    this.filter.update((filter) => ({ ...filter, ...patch }));
    return this.go(1);
  }

  reload(): Promise<void> {
    return this.go(this.pageNumber);
  }
}
