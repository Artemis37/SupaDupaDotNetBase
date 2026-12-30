import { signal } from '@angular/core';
import { ApiError } from '../core/api.service';

/**
 * Busy/error/success state for one button or form. `run` clears the previous outcome,
 * awaits the call and keeps the ApiError for <app-status> to show.
 */
export class Action {
  readonly busy = signal(false);
  readonly error = signal<ApiError | null>(null);
  readonly success = signal<string | null>(null);

  async run<T>(fn: () => Promise<T>, successMessage?: string | ((result: T) => string)): Promise<T | undefined> {
    this.busy.set(true);
    this.error.set(null);
    this.success.set(null);
    try {
      const result = await fn();
      if (successMessage) {
        this.success.set(typeof successMessage === 'function' ? successMessage(result) : successMessage);
      }
      return result;
    } catch (error) {
      this.error.set(ApiError.from(error));
      return undefined;
    } finally {
      this.busy.set(false);
    }
  }
}
