import { CurrencyPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiError, ApiService } from '../../core/api.service';
import { ImportedVehicleStatus, InventoryItemDto } from '../../core/models';
import { Action } from '../../shared/action';
import { DialogComponent } from '../../shared/dialog';
import { ListComponent } from '../../shared/list';
import { money } from '../../shared/money';
import { PagedList } from '../../shared/paged-list';
import { PICKER_SIZE, PickerComponent, PickerOption } from '../../shared/picker';
import { SearchComponent } from '../../shared/search';
import { Toasts } from '../../shared/toasts';
import { failureText } from './failure-text';

interface SaleForm {
  vehicle: InventoryItemDto;
  customer: PickerOption | null;
  price: number | null;
}

@Component({
  selector: 'app-agency-inventory',
  imports: [FormsModule, CurrencyPipe, RouterLink, DialogComponent, ListComponent, PickerComponent, SearchComponent],
  templateUrl: './inventory.html',
})
export class AgencyInventory {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(Toasts);

  protected readonly vehicles = new PagedList(
    (q: { searchText: string; status: ImportedVehicleStatus | null; pageNumber: number; pageSize: number }) => this.api.getInventory(q),
    { searchText: '', status: null as ImportedVehicleStatus | null },
  );

  protected readonly selling = signal<SaleForm | null>(null);
  protected readonly sale = new Action();
  /** A sale that wasn't completed, of a vehicle that is no longer in stock, and why. */
  protected readonly notCompleted = signal<{ vehicle: InventoryItemDto; reason: string } | null>(null);

  private left = false;

  constructor() {
    void this.vehicles.go(1);
    inject(DestroyRef).onDestroy(() => (this.left = true));
  }

  // @BR-platform-ui-016
  protected readonly findCustomers = async (text: string): Promise<PickerOption[]> => {
    const page = await this.api.getCustomers({ searchText: text, pageSize: PICKER_SIZE + 1 });
    return page.items.map((c) => ({ id: c.id, label: c.fullName, hint: c.email ?? c.phoneNumber ?? undefined }));
  };

  protected startSale(vehicle: InventoryItemDto): void {
    this.selling.set({ vehicle, customer: null, price: vehicle.purchasePrice });
  }

  // @BR-platform-ui-012
  protected async sell({ vehicle, customer, price }: SaleForm): Promise<void> {
    let now = vehicle;
    await this.sale.run(async () => {
      try {
        const order = await this.api.createOrder({ importedVehicleId: vehicle.id, customerId: customer!.id, amount: price! });
        // @BR-platform-ui-013
        // A failed order is a normal answer, not an error of the service.
        if (order.status !== 'Completed') throw new ApiError(`Order ${order.id} failed. ${failureText(order.failureReason)}.`, 200);
      } catch (error) {
        // Asked while the dialog is still busy, so that it doesn't offer a reserved vehicle again.
        const page = await this.api.getInventory({ ids: [vehicle.id] }).catch(() => null);
        now = page?.items[0] ?? vehicle;
        throw error;
      }
    });

    const error = this.sale.error();
    if (!error) {
      this.selling.set(null);
      this.toasts.show(`${vehicle.modelName} ${vehicle.variantName} sold to ${customer!.label} for ${money(price!)}.`);
    } else if (this.left) {
      // The user opened another section, so the dialog with the reason is gone.
      this.toasts.show(`The sale of ${vehicle.modelName} ${vehicle.variantName} wasn't completed. ${error.message}`);
    } else if (now.status !== 'InStock') {
      this.selling.set(null);
      this.notCompleted.set({ vehicle: now, reason: error.message });
    }
    void this.vehicles.reload();
  }
}
