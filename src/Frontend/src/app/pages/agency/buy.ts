import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { CatalogItemDto, VehicleType } from '../../core/models';
import { Action } from '../../shared/action';
import { DialogComponent } from '../../shared/dialog';
import { ListComponent } from '../../shared/list';
import { money } from '../../shared/money';
import { PagedList } from '../../shared/paged-list';
import { SearchComponent } from '../../shared/search';
import { Toasts } from '../../shared/toasts';

/** The service refuses more in one import. */
const MAX_QUANTITY = 100;

interface PurchaseForm {
  item: CatalogItemDto;
  quantity: number | null;
}

/** What all manufacturers offer. Only variants with available vehicles are listed. */
@Component({
  selector: 'app-agency-buy-vehicles',
  imports: [FormsModule, CurrencyPipe, DecimalPipe, DialogComponent, ListComponent, SearchComponent],
  templateUrl: './buy.html',
})
export class AgencyBuyVehicles {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(Toasts);

  protected readonly catalog = new PagedList(
    (q: { searchText: string; type: VehicleType | null; pageNumber: number; pageSize: number }) => this.api.getCatalog(q),
    { searchText: '', type: null as VehicleType | null },
  );

  protected readonly buying = signal<PurchaseForm | null>(null);
  protected readonly purchase = new Action();

  private left = false;

  constructor() {
    void this.catalog.go(1);
    inject(DestroyRef).onDestroy(() => (this.left = true));
  }

  protected most(item: CatalogItemDto): number {
    return Math.min(MAX_QUANTITY, item.availableCount);
  }

  protected start(item: CatalogItemDto): void {
    this.buying.set({ item, quantity: 1 });
  }

  protected async buy({ item, quantity }: PurchaseForm): Promise<void> {
    const bought = await this.purchase.run(() => this.api.importVehicles({ variantId: item.variantId, quantity: quantity! }));
    if (bought) {
      this.buying.set(null);
      // The price may have changed since the catalog was loaded.
      const changed = money(bought.totalAmount) !== money(item.price * quantity!) ? ' The price had changed.' : '';
      this.toasts.show(
        `${bought.vehicles.length} × ${item.modelName} ${item.variantName} bought for ${money(bought.totalAmount)}.${changed} Now in your inventory.`,
      );
    } else if (this.left) {
      // The user opened another section, so the dialog with the reason is gone.
      this.toasts.show(`${item.modelName} ${item.variantName} not bought. ${this.purchase.error()?.message}`);
    }
    await this.catalog.reload();
    if (bought || this.catalog.error()) return;

    // Refused, often because others bought some meanwhile: the open dialog goes on with what is available now.
    // A variant without available vehicles is no longer in the catalog.
    const now = this.catalog.page()?.items.find((i) => i.variantId === item.variantId) ?? { ...item, availableCount: 0 };
    this.buying.update((form) => (form?.item === item ? { ...form, item: now } : form));
  }
}
