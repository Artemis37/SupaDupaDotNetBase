import { DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { PagedResult, VehicleModelDto, VehicleType } from '../../core/models';
import { Action } from '../../shared/action';
import { ConfirmComponent } from '../../shared/confirm';
import { DialogComponent } from '../../shared/dialog';
import { ListComponent } from '../../shared/list';
import { PagedList } from '../../shared/paged-list';
import { SearchComponent } from '../../shared/search';
import { Toasts } from '../../shared/toasts';
import { ModelVariants } from './variants';

interface ModelForm {
  /** null for a new one. */
  id: number | null;
  name: string;
  type: VehicleType;
}

@Component({
  selector: 'app-manufacturer-models',
  imports: [FormsModule, DecimalPipe, ConfirmComponent, DialogComponent, ListComponent, SearchComponent, ModelVariants],
  templateUrl: './models.html',
})
export class ManufacturerModels {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(Toasts);

  protected readonly models = new PagedList(
    (q: { searchText: string; pageNumber: number; pageSize: number }) => this.find(q),
    { searchText: '' },
  );
  /** Everything the service has. Searching and paging don't ask it again. */
  private all: Promise<VehicleModelDto[]> | null = null;

  /** The id of the model whose variants are shown. */
  protected readonly opened = signal<number | null>(null);
  protected readonly editing = signal<ModelForm | null>(null);
  protected readonly saving = new Action();
  protected readonly toDelete = signal<VehicleModelDto | null>(null);
  protected readonly deleting = new Action();

  constructor() {
    void this.models.go(1);
  }

  protected available(model: VehicleModelDto): number {
    return model.variants.reduce((sum, v) => sum + v.availableCount, 0);
  }

  protected toggle(id: number): void {
    this.opened.update((opened) => (opened === id ? null : id));
  }

  protected add(): void {
    this.editing.set({ id: null, name: '', type: 'Car' });
  }

  protected edit(m: VehicleModelDto): void {
    this.editing.set({ id: m.id, name: m.name, type: m.type });
  }

  protected async save(form: ModelForm): Promise<void> {
    const body = { name: form.name.trim(), type: form.type };
    const newId = await this.saving.run(async () => {
      if (form.id === null) return this.api.createModel(body);
      await this.api.updateModel(form.id, body);
      return null;
    });
    if (!this.saving.error()) {
      this.editing.set(null);
      if (newId) this.opened.set(newId); // its variants come next
      this.toasts.show(form.id === null ? `Model ${body.name} added.` : `Model ${body.name} saved.`);
    }
    this.reload();
  }

  protected async remove(m: VehicleModelDto): Promise<void> {
    await this.deleting.run(() => this.api.deleteModel(m.id));
    if (!this.deleting.error()) {
      this.toDelete.set(null);
      this.toasts.show(`Model ${m.name} deleted.`);
    }
    this.reload();
  }

  protected reload(): void {
    this.all = null;
    void this.models.reload();
  }

  // @ADR-platform-ui-008
  /** Newest first, so that a new model is easy to find. */
  private async find(q: { searchText: string; pageNumber: number; pageSize: number }): Promise<PagedResult<VehicleModelDto>> {
    this.all ??= this.api.getModels().catch((error) => {
      this.all = null;
      throw error;
    });
    const text = q.searchText.toLowerCase();
    const found = (await this.all)
      .filter((m) => [m, ...m.variants].some(({ name }) => name.toLowerCase().includes(text)))
      .sort((a, b) => b.id - a.id);
    const start = (q.pageNumber - 1) * q.pageSize;
    return {
      items: found.slice(start, start + q.pageSize),
      totalCount: found.length,
      pageNumber: q.pageNumber,
      pageSize: q.pageSize,
      totalPages: Math.ceil(found.length / q.pageSize),
    };
  }
}
