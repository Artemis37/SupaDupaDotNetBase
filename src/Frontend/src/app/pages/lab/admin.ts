import { DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiError, ApiService } from '../../core/api.service';
import { PaymentMode, SyncStatusDto } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';

const POLL_MS = 3000;

/** Vehicle sync, mock vehicles and the behaviour of the fake payment provider. */
@Component({
  selector: 'app-lab-admin',
  imports: [FormsModule, DatePipe, StatusComponent],
  templateUrl: './admin.html',
})
export class LabAdminComponent {
  private readonly api = inject(ApiService);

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

  constructor() {
    void this.loadSync();
    void this.loadPaymentMode();
    const timer = setInterval(() => {
      if (!document.hidden) void this.loadSync();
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
}
