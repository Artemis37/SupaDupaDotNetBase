import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { VehicleDto, VehicleModelDto, VehicleStatus } from '../../core/models';
import { Action } from '../../shared/action';
import { ConfirmComponent } from '../../shared/confirm';
import { DialogComponent } from '../../shared/dialog';
import { ListComponent } from '../../shared/list';
import { PagedList } from '../../shared/paged-list';
import { PickerComponent, PickerOption } from '../../shared/picker';
import { SearchComponent } from '../../shared/search';
import { Toasts } from '../../shared/toasts';

interface VehicleForm {
  /** null for a new one. */
  id: number | null;
  variant: PickerOption | null;
  vin: string;
  color: string;
}

@Component({
  selector: 'app-manufacturer-vehicles',
  imports: [FormsModule, DatePipe, ConfirmComponent, DialogComponent, ListComponent, PickerComponent, SearchComponent],
  templateUrl: './vehicles.html',
})
export class ManufacturerVehicles {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(Toasts);

  protected readonly vehicles = new PagedList(
    (q: { searchText: string; variantId: number | null; status: VehicleStatus | null; pageNumber: number; pageSize: number }) =>
      this.api.getVehicles(q),
    { searchText: '', variantId: null as number | null, status: null as VehicleStatus | null },
  );

  protected readonly editing = signal<VehicleForm | null>(null);
  protected readonly saving = new Action();
  protected readonly toDelete = signal<VehicleDto | null>(null);
  protected readonly deleting = new Action();

  private models: VehicleModelDto[] = [];

  constructor() {
    void this.vehicles.go(1);
  }

  // @ADR-platform-ui-008
  /** For the pickers. The models are loaded when one opens, and searched here. */
  protected readonly findVariants = async (text: string): Promise<PickerOption[]> => {
    if (text === '' || this.models.length === 0) this.models = await this.api.getModels();
    return this.models
      .flatMap((m) => m.variants.map((v) => ({ id: v.id, label: `${m.name} ${v.name}`, hint: `${v.availableCount} available` })))
      .filter((option) => option.label.toLowerCase().includes(text.toLowerCase()))
      .sort((a, b) => a.label.localeCompare(b.label));
  };

  protected add(): void {
    this.editing.set({ id: null, variant: null, vin: '', color: '' });
  }

  protected edit(v: VehicleDto): void {
    this.editing.set({ id: v.id, variant: { id: v.variantId, label: `${v.modelName} ${v.variantName}` }, vin: v.vin, color: v.color });
  }

  protected async save(form: VehicleForm): Promise<void> {
    const body = { vin: form.vin.toUpperCase(), color: form.color };
    await this.saving.run(() =>
      form.id === null ? this.api.createVehicle({ variantId: form.variant!.id, ...body }) : this.api.updateVehicle(form.id, body),
    );
    if (!this.saving.error()) {
      this.editing.set(null);
      this.toasts.show(form.id === null ? `Vehicle ${body.vin} added.` : `Vehicle ${body.vin} saved.`);
    }
    void this.vehicles.reload(); // after a refusal too: an agency may have bought it meanwhile
  }

  protected async remove(v: VehicleDto): Promise<void> {
    await this.deleting.run(() => this.api.deleteVehicle(v.id));
    if (!this.deleting.error()) {
      this.toDelete.set(null);
      this.toasts.show(`Vehicle ${v.vin} deleted.`);
    }
    void this.vehicles.reload();
  }
}
