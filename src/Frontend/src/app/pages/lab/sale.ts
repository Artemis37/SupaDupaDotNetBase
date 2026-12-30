import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiError, ApiService } from '../../core/api.service';
import { CustomerDto, InventoryItemDto, OrderDto, PaymentDto } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';

/** Sells a vehicle and compares what Sales and Payment each recorded. */
@Component({
  selector: 'app-lab-sale',
  imports: [FormsModule, DatePipe, CurrencyPipe, StatusComponent],
  templateUrl: './sale.html',
})
export class LabSaleComponent {
  private readonly api = inject(ApiService);

  protected readonly vehicles = signal<InventoryItemDto[]>([]);
  protected readonly customers = signal<CustomerDto[]>([]);
  protected readonly orders = signal<OrderDto[]>([]);
  protected readonly payments = signal<PaymentDto[]>([]);
  protected readonly reservedCount = signal(0);
  protected readonly loadAction = new Action();
  protected readonly orderAction = new Action();
  protected orderForm: { vehicleId: number | null; customerId: number | null; amount: number | null } = { vehicleId: null, customerId: null, amount: null };

  constructor() {
    void this.loadSales();
  }

  async loadSales(): Promise<void> {
    await this.loadAction.run(async () => {
      const [inStock, reserved, customers, orders, payments] = await Promise.all([
        this.api.getInventory({ status: 'InStock', pageNumber: 1, pageSize: 100 }),
        this.api.getInventory({ status: 'Reserved', pageNumber: 1, pageSize: 1 }),
        this.api.getCustomers({ pageNumber: 1, pageSize: 100 }),
        this.api.getOrders({ pageSize: 20 }),
        this.api.getPayments(),
      ]);
      this.vehicles.set(inStock.items);
      this.reservedCount.set(reserved.totalCount);
      this.customers.set(customers.items);
      this.orders.set(orders.items);
      this.payments.set(payments);
      this.orderForm.customerId ??= customers.items[0]?.id ?? null;
      if (!inStock.items.some((v) => v.id === this.orderForm.vehicleId)) this.pickVehicle(inStock.items[0]?.id ?? null);
    });
  }

  pickVehicle(id: number | null): void {
    this.orderForm.vehicleId = id;
    this.orderForm.amount = this.vehicles().find((v) => v.id === id)?.purchasePrice ?? null;
  }

  async placeOrder(): Promise<void> {
    const { vehicleId, customerId, amount } = this.orderForm;
    if (vehicleId === null || customerId === null || amount === null) return;
    await this.orderAction.run(
      async () => {
        const order = await this.api.createOrder({ importedVehicleId: vehicleId, customerId, amount });
        if (order.status !== 'Completed') throw new ApiError(`Order #${order.id} failed. ${order.failureReason}`, 0);
        return order;
      },
      (order) => `Order #${order.id} completed.`,
    );
    await this.loadSales();
  }

  /** What the Payment service recorded for an order, whatever the order itself says. */
  protected paymentOf(order: OrderDto): PaymentDto | undefined {
    return this.payments().find((p) => p.orderId === order.id);
  }
}
