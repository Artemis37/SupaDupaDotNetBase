import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiError, ApiService } from '../../core/api.service';
import { CustomerDto, InventoryItemDto, OrderDto, PaymentDto } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { PICKER_SIZE, PickerComponent, PickerOption } from '../../shared/picker';
import { StatusComponent } from '../../shared/status';

/** How many orders are compared. Payment only answers with the agency's 20 latest payments. */
const LATEST = 20;

interface VehicleOption extends PickerOption {
  price: number;
}

/** Sells a vehicle and compares what Sales and Payment each recorded. */
@Component({
  selector: 'app-lab-sale',
  imports: [FormsModule, CurrencyPipe, DatePipe, DecimalPipe, RouterLink, PickerComponent, StatusComponent],
  templateUrl: './sale.html',
})
export class LabSale {
  private readonly api = inject(ApiService);

  /** The Agency platform chooses its own account, so the user has to know which one this is. */
  protected readonly username = inject(SessionService).selected('labAgency')?.username;

  protected readonly vehicle = signal<PickerOption | null>(null);
  protected readonly customer = signal<PickerOption | null>(null);
  protected readonly amount = signal<number | null>(null);
  protected readonly selling = new Action();

  /** What the services answered last, or null before the first answer. */
  protected readonly state = signal<{ inStock: number; reserved: number; customers: number; orders: OrderDto[]; payments: PaymentDto[] } | null>(null);
  protected readonly loading = new Action();

  constructor() {
    void this.load();
  }

  protected readonly findVehicles = async (text: string): Promise<PickerOption[]> =>
    (await this.api.getInventory({ searchText: text, status: 'InStock', pageSize: PICKER_SIZE + 1 })).items.map(vehicleOption);

  protected readonly findCustomers = async (text: string): Promise<PickerOption[]> =>
    (await this.api.getCustomers({ searchText: text, pageSize: PICKER_SIZE + 1 })).items.map(customerOption);

  protected async load(): Promise<void> {
    await this.loading.run(async () => {
      const [inStock, reserved, customers, orders, payments] = await Promise.all([
        this.api.getInventory({ status: 'InStock', pageSize: 1 }),
        this.api.getInventory({ status: 'Reserved', pageSize: 1 }),
        this.api.getCustomers({ pageSize: 1 }),
        this.api.getOrders({ pageSize: LATEST }),
        this.api.getPayments(),
      ]);
      // A sale can start right away: the first of each is chosen.
      if (!this.vehicle() && inStock.items[0]) this.pickVehicle(vehicleOption(inStock.items[0]));
      if (!this.customer() && customers.items[0]) this.customer.set(customerOption(customers.items[0]));
      this.state.set({
        inStock: inStock.totalCount,
        reserved: reserved.totalCount,
        customers: customers.totalCount,
        orders: orders.items,
        payments,
      });
    });
  }

  protected pickVehicle(option: PickerOption | null): void {
    this.vehicle.set(option);
    this.amount.set((option as VehicleOption | null)?.price ?? null);
  }

  protected async sell(): Promise<void> {
    const vehicle = this.vehicle();
    const customer = this.customer();
    const amount = this.amount();
    if (this.selling.busy() || !vehicle || !customer || amount === null) return;

    await this.selling.run(
      async () => {
        const order = await this.api.createOrder({ importedVehicleId: vehicle.id, customerId: customer.id, amount });
        // A failed order is a normal answer, not an error of the service.
        if (order.status !== 'Completed') throw new ApiError(`Order ${order.id} failed. ${(order.failureReason ?? 'No reason was given').replace(/\.?$/, '.')}`, 200);
        return order;
      },
      (order) => `Order ${order.id} completed.`,
    );
    // Sold, or held by a failed order, also when the answer was lost: `load` chooses one that is in stock.
    this.pickVehicle(null);
    await this.load();
  }

  /** What Payment recorded for an order, whatever the order itself says. Paying twice shows twice. */
  protected paymentsOf(order: OrderDto): PaymentDto[] {
    return this.state()?.payments.filter((p) => p.orderId === order.id) ?? [];
  }
}

function vehicleOption(v: InventoryItemDto): VehicleOption {
  return { id: v.id, label: `#${v.id} ${v.modelName} ${v.variantName}, ${v.color}`, hint: v.vin, price: v.purchasePrice };
}

function customerOption(c: CustomerDto): PickerOption {
  return { id: c.id, label: c.fullName, hint: c.email ?? c.phoneNumber ?? undefined };
}
