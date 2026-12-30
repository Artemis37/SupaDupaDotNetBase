import { inject, Injectable, signal } from '@angular/core';
import { ApiService } from '../../core/api.service';
import { ManufacturerDto } from '../../core/models';
import { Action } from '../../shared/action';
import { injectCompanyName } from '../../shared/area';

/** The profile of the account. The workspace provides it, so that its sections share one. */
@Injectable()
export class ManufacturerProfile {
  /** undefined until it is loaded, null when the account has none yet. */
  readonly current = signal<ManufacturerDto | null | undefined>(undefined);
  readonly loading = new Action();
  readonly saving = new Action();

  private readonly api = inject(ApiService);
  private readonly company = injectCompanyName();

  async load(): Promise<void> {
    const profile = await this.loading.run(() => this.api.getMyManufacturer());
    if (profile !== undefined) this.show(profile);
  }

  /** Whether it was saved. The reason if not is in `saving`. */
  async save(form: ProfileForm): Promise<boolean> {
    const profile = await this.saving.run(async () => {
      const body = { name: form.name.trim(), country: form.country.trim() || null };
      const current = this.current();
      if (current) {
        await this.api.updateManufacturer(body);
        return { ...current, ...body };
      }
      try {
        await this.api.createManufacturer(body);
      } catch (error) {
        // It may exist already: made in another window, or by an earlier try whose answer got lost.
        const existing = await this.api.getMyManufacturer().catch(() => null);
        if (existing) return existing;
        throw error;
      }
      return this.api.getMyManufacturer();
    });
    if (!profile) return false;
    this.show(profile);
    return true;
  }

  private show(profile: ManufacturerDto | null): void {
    this.current.set(profile);
    this.company.set(profile?.name ?? null);
  }
}

export interface ProfileForm {
  name: string;
  country: string;
}
