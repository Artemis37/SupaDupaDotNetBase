import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { VehicleModelDto, VehicleVariantDto } from '../../core/models';
import { Action } from '../../shared/action';
import { ConfirmComponent } from '../../shared/confirm';
import { DialogComponent } from '../../shared/dialog';
import { Toasts } from '../../shared/toasts';

interface VariantForm {
  /** null for a new one. */
  id: number | null;
  name: string;
  price: number | null;
}

/** The variants of one model, inside its row. */
@Component({
  selector: 'app-model-variants',
  imports: [FormsModule, CurrencyPipe, DecimalPipe, ConfirmComponent, DialogComponent],
  templateUrl: './variants.html',
})
export class ModelVariants {
  readonly model = input.required<VehicleModelDto>();
  /** The models have to be loaded again. */
  readonly changed = output<void>();

  private readonly api = inject(ApiService);
  private readonly toasts = inject(Toasts);

  protected readonly editing = signal<VariantForm | null>(null);
  protected readonly saving = new Action();
  protected readonly toDelete = signal<VehicleVariantDto | null>(null);
  protected readonly deleting = new Action();

  protected add(): void {
    this.editing.set({ id: null, name: '', price: null });
  }

  protected edit(v: VehicleVariantDto): void {
    this.editing.set({ id: v.id, name: v.name, price: v.price });
  }

  protected async save(form: VariantForm): Promise<void> {
    const modelId = this.model().id;
    const body = { name: form.name.trim(), price: form.price! };
    await this.saving.run<unknown>(() =>
      form.id === null ? this.api.createVariant(modelId, body) : this.api.updateVariant(modelId, form.id, body),
    );
    if (!this.saving.error()) {
      this.editing.set(null);
      this.toasts.show(form.id === null ? `Variant ${body.name} added.` : `Variant ${body.name} saved.`);
    }
    this.changed.emit();
  }

  protected async remove(v: VehicleVariantDto): Promise<void> {
    await this.deleting.run(() => this.api.deleteVariant(this.model().id, v.id));
    if (!this.deleting.error()) {
      this.toDelete.set(null);
      this.toasts.show(`Variant ${v.name} deleted.`);
    }
    this.changed.emit();
  }
}
