import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiError, ApiService } from '../../core/api.service';
import { CustomerDto, InventoryItemDto, OrderDto, PaymentDto, PaymentMode, SyncStatusDto } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { RoleGuardComponent } from '../../shared/role-guard';
import { StatusComponent } from '../../shared/status';
import { LoadTestsComponent } from './load-tests';

const POLL_MS = 3000;

/** Admin controls for the sync, mock data and fake payments, and (as an agency) sales that cross three services. */
@Component({
  selector: 'app-lab-page',
  imports: [FormsModule, DatePipe, CurrencyPipe, StatusComponent, RoleGuardComponent, LoadTestsComponent],
  templateUrl: './lab.html',
})
export class LabPage {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionService);
  protected readonly isAdmin = computed(() => this.session.active()?.role === 'Admin');

  protected readonly tab = signal<'admin' | 'load' | 'sales'>('admin');

  // Sync
  protected readonly sync = signal<SyncStatusDto | null>(null);
  protected readonly syncError = new Action();
  protected readonly switchAction = new Action();
  protected readonly runAction = new Action();
  protected readonly canStop = computed(() => {
    const status = this.sync();
    return !!status && (status.enabled || status.recentRuns.some((r) => r.status === 'Running'));
  });

  // Mock data
  protected mockCount = 1000;
  protected readonly mockAction = new Action();

  // Payment behaviour
  protected readonly paymentModes: { value: PaymentMode; label: string }[] = [
    { value: 'Approve', label: 'Approve' },
    { value: 'Decline', label: 'Decline' },
    { value: 'Slow', label: 'Approve after 5 seconds' },
    { value: 'ChargeThenHang', label: 'Charge, then never answer in time' },
  ];
  protected readonly paymentMode = signal<PaymentMode | null>(null);
  protected readonly modeAction = new Action();

  // Sales
  protected readonly vehicles = signal<InventoryItemDto[]>([]);
  protected readonly customers = signal<CustomerDto[]>([]);
  protected readonly orders = signal<OrderDto[]>([]);
  protected readonly payments = signal<PaymentDto[]>([]);
  protected readonly reservedCount = signal(0);
  protected readonly loadAction = new Action();
  protected readonly orderAction = new Action();
  protected orderForm: { vehicleId: number | null; customerId: number | null; amount: number | null } = { vehicleId: null, customerId: null, amount: null };

  constructor() {
    effect(() => {
      const role = this.session.active()?.role;
      untracked(() => {
        if (role === 'Admin') {
          if (this.tab() === 'sales') this.tab.set('admin');
          void this.loadSync();
          void this.loadPaymentMode();
        } else if (role === 'Agency') {
          this.tab.set('sales');
          void this.loadSales();
        }
      });
    });

    const timer = setInterval(() => {
      if (this.tab() === 'admin' && this.session.active()?.role === 'Admin' && !document.hidden) void this.loadSync();
    }, POLL_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  // ---------- sync ----------
  async loadSync(): Promise<void> {
    const status = await this.syncError.run(() => this.api.getSyncStatus());
    if (status) this.sync.set(status);
  }

  async startJob(): Promise<void> {
    await this.switchAction.run(() => this.api.startSyncJob(), 'Scheduled sync is on.');
    await this.loadSync();
  }

  async stopJob(): Promise<void> {
    await this.switchAction.run(() => this.api.stopSyncJob(), 'Scheduled sync is off. A sync in progress ends after its current batch.');
    await this.loadSync();
  }

  async syncNow(): Promise<void> {
    await this.runAction.run(
      async () => {
        const run = await this.api.runSync();
        if (run.status === 'Failed') throw new ApiError(`Sync #${run.id} failed. ${run.error}`, 0);
        return run;
      },
      (run) => `Sync #${run.id} ${run.status.toLowerCase()}: ${run.vehiclesRead.toLocaleString()} vehicles read.`,
    );
    await this.loadSync();
  }

  // ---------- mock data & payment ----------
  async createMock(): Promise<void> {
    await this.mockAction.run(() => this.api.createMockVehicles(this.mockCount), (n) => `Added ${n.toLocaleString()} vehicles to Mock Motors. Sync to copy them.`);
  }

  async loadPaymentMode(): Promise<void> {
    const mode = await this.modeAction.run(() => this.api.getPaymentMode());
    if (mode) this.paymentMode.set(mode);
  }

  async setPaymentMode(mode: PaymentMode): Promise<void> {
    const saved = await this.modeAction.run(() => this.api.setPaymentMode(mode), 'Applies to the next payments.');
    if (saved) this.paymentMode.set(saved);
  }

  // ---------- sales ----------
  async loadSales(): Promise<void> {
    await this.loadAction.run(async () => {
      const [inStock, reserved, customers, orders, payments] = await Promise.all([
        this.api.getInventory({ status: 'InStock', pageNumber: 1, pageSize: 100 }),
        this.api.getInventory({ status: 'Reserved', pageNumber: 1, pageSize: 1 }),
        this.api.getCustomers({ pageNumber: 1, pageSize: 100 }),
        this.api.getOrders(),
        this.api.getPayments(),
      ]);
      this.vehicles.set(inStock.items);
      this.reservedCount.set(reserved.totalCount);
      this.customers.set(customers.items);
      this.orders.set(orders);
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
