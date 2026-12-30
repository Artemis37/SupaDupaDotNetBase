import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiError, ApiService } from '../../core/api.service';
import { PaymentMode, SyncStatusDto } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';
import { Polled } from './polled';

const POLL_MS = 3000;

/** The vehicle sync, and how the fake payment provider behaves. */
@Component({
  selector: 'app-lab-sync-and-payments',
  imports: [FormsModule, DatePipe, DecimalPipe, RouterLink, StatusComponent],
  templateUrl: './sync-and-payments.html',
})
export class LabSyncAndPayments {
  private readonly api = inject(ApiService);

  // Sync
  protected readonly sync = new Polled<SyncStatusDto>(() => this.api.getSyncStatus(), POLL_MS, inject(DestroyRef));
  protected readonly syncError = computed(() => (this.sync.error() ? ApiError.from(this.sync.error()).message : null));
  protected readonly running = new Action();
  protected readonly switching = new Action();
  protected readonly canStop = computed(() => {
    const status = this.sync.value();
    return !!status && (status.enabled || status.recentRuns.some((r) => r.status === 'Running'));
  });

  // Payments
  protected readonly paymentModes: { value: PaymentMode; label: string; effect: string }[] = [
    { value: 'Approve', label: 'Approve', effect: 'Every payment is charged at once.' },
    { value: 'Decline', label: 'Decline', effect: 'Every payment is refused, and nothing is charged.' },
    { value: 'Slow', label: 'Approve after 5 seconds', effect: 'Every payment is charged, but the answer takes a while.' },
    {
      value: 'ChargeThenHang',
      label: 'Charge, then never answer in time',
      effect: 'Every payment is charged, but Sales gives up waiting before it hears that.',
    },
  ];
  protected readonly paymentMode = signal<PaymentMode | null>(null);
  /** What the service has, while `paymentMode` is what the user chose. */
  private savedMode: PaymentMode | null = null;
  protected readonly modeEffect = computed(() => this.paymentModes.find((m) => m.value === this.paymentMode())?.effect);
  protected readonly loadingMode = new Action();
  protected readonly savingMode = new Action();

  constructor() {
    void this.loadPaymentMode();
  }

  // ---------- sync ----------
  protected async start(): Promise<void> {
    await this.switching.run(() => this.api.startSyncJob(), 'The schedule is on.');
    await this.sync.refresh();
  }

  protected async stop(): Promise<void> {
    await this.switching.run(() => this.api.stopSyncJob(), 'The schedule is off. A sync in progress ends after its current batch.');
    await this.sync.refresh();
  }

  protected async syncNow(): Promise<void> {
    await this.running.run(
      async () => {
        const run = await this.api.runSync();
        // A failed sync is a normal answer, not an error of the service.
        if (run.status === 'Failed') throw new ApiError(`Sync ${run.id} failed. ${run.error}`, 200);
        return run;
      },
      (run) => `Sync ${run.id} ${run.status.toLowerCase()}. Vehicles read: ${run.vehiclesRead.toLocaleString('en-US')}.`,
    );
    await this.sync.refresh();
  }

  // ---------- payments ----------
  protected async loadPaymentMode(): Promise<void> {
    const mode = await this.loadingMode.run(() => this.api.getPaymentMode());
    if (!mode) return;
    this.savedMode = mode;
    this.paymentMode.set(mode);
  }

  protected async setPaymentMode(mode: PaymentMode): Promise<void> {
    this.paymentMode.set(mode);
    if (this.savingMode.busy()) return; // the save in progress goes on with this choice

    while (this.paymentMode() !== this.savedMode) {
      const chosen = this.paymentMode()!;
      const saved = await this.savingMode.run(() => this.api.setPaymentMode(chosen), 'Saved. It applies to the next payments.');
      if (!saved) {
        this.paymentMode.set(this.savedMode); // back to what the service still has
        return;
      }
      this.savedMode = chosen;
    }
  }
}
