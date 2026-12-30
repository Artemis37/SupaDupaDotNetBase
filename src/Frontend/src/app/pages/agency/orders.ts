import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { CustomerDto, InventoryItemDto, OrderDto, OrderStatus, PagedResult } from '../../core/models';
import { ListComponent } from '../../shared/list';
import { PagedList } from '../../shared/paged-list';
import { failureText } from './failure-text';

interface OrderRow extends OrderDto {
  vehicle?: InventoryItemDto;
  /** Missing when the customer was deleted. */
  customer?: CustomerDto;
  /** Whether vehicles and customers could be looked up. */
  namesLoaded: boolean;
}

// @BR-platform-ui-009
/** Every attempt to sell a vehicle, failed ones included. There is nothing to edit or delete. */
@Component({
  selector: 'app-agency-orders',
  imports: [FormsModule, CurrencyPipe, DatePipe, RouterLink, ListComponent],
  templateUrl: './orders.html',
})
export class AgencyOrders {
  private readonly api = inject(ApiService);

  protected readonly orders = new PagedList(
    (q: { status: OrderStatus | null; pageNumber: number; pageSize: number }) => this.find(q),
    { status: null as OrderStatus | null },
  );
  protected readonly namesMissing = computed(() => this.orders.page()?.items.some((o) => !o.namesLoaded) ?? false);
  protected readonly failureText = failureText;

  constructor() {
    void this.orders.go(1);
  }

  // @ADR-platform-ui-004
  /** Orders have only the ids of the vehicle and the customer, so both are looked up for the page. */
  private async find(q: { status: OrderStatus | null; pageNumber: number; pageSize: number }): Promise<PagedResult<OrderRow>> {
    const page = await this.api.getOrders(q);
    const [vehicles, customers] = await Promise.all([
      this.lookUp(page.items.map((o) => o.importedVehicleId), (query) => this.api.getInventory(query)),
      this.lookUp(page.items.map((o) => o.customerId), (query) => this.api.getCustomers(query)),
    ]);
    const items = page.items.map((o) => ({
      ...o,
      vehicle: vehicles?.get(o.importedVehicleId),
      customer: customers?.get(o.customerId),
      namesLoaded: vehicles !== null && customers !== null,
    }));
    return { ...page, items };
  }

  /** The records with these ids, or null when they can't be loaded: the orders are shown without them. */
  private async lookUp<T extends { id: number }>(
    ids: number[],
    load: (query: { ids: number[]; pageSize: number }) => Promise<PagedResult<T>>,
  ): Promise<Map<number, T> | null> {
    const unique = [...new Set(ids)];
    if (unique.length === 0) return new Map(); // no ids would mean all records
    const page = await load({ ids: unique, pageSize: unique.length }).catch(() => null);
    return page && new Map(page.items.map((record) => [record.id, record]));
  }
}
