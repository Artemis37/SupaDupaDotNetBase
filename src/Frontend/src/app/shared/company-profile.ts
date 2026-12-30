import { signal } from '@angular/core';
import { Action } from './action';
import { injectCompanyName } from './area';

/**
 * The profile of the account: the company behind it. A platform makes its own from this,
 * and its workspace provides it, so that all sections share one.
 */
export abstract class CompanyProfile<T extends { name: string }, Form> {
  /** undefined until it is loaded, null when the account has none yet. */
  readonly current = signal<T | null | undefined>(undefined);
  readonly loading = new Action();
  readonly saving = new Action();

  private readonly company = injectCompanyName();

  protected abstract get(): Promise<T | null>;
  protected abstract create(form: Form): Promise<unknown>;
  protected abstract update(form: Form): Promise<unknown>;
  /** What the service keeps of a form. */
  protected abstract clean(form: Form): Form & Partial<T>;

  async load(): Promise<void> {
    const profile = await this.loading.run(() => this.get());
    if (profile !== undefined) this.show(profile);
  }

  /** Whether it was saved. The reason if not is in `saving`. */
  async save(form: Form): Promise<boolean> {
    const profile = await this.saving.run(async () => {
      const cleaned = this.clean(form);
      const current = this.current();
      if (current) {
        await this.update(cleaned);
        return { ...current, ...cleaned };
      }
      try {
        await this.create(cleaned);
      } catch (error) {
        // It may exist already: made in another window, or by an earlier try whose answer got lost.
        const existing = await this.get().catch(() => null);
        if (existing) return existing;
        throw error;
      }
      return this.get();
    });
    if (!profile) return false;
    this.show(profile);
    return true;
  }

  private show(profile: T | null): void {
    this.current.set(profile);
    this.company.set(profile?.name ?? null);
  }
}
