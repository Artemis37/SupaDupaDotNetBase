import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiError, ApiService } from '../../core/api.service';
import { HardwareLimitDto, LoadTestOverviewDto } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';
import { Polled } from './polled';

const POLL_MS = 2000;

const SERVICE_LABELS: Record<string, string> = {
  identity: 'Identity',
  manufacturer: 'Manufacturer',
  'sql-manufacturer': 'Manufacturer database',
  agency: 'Agency',
  sync: 'Sync',
  sales: 'Sales',
  payment: 'Payment',
  'sql-agency': 'Agency database',
};

/** Load-test mode, hardware limits, the running load test and the latest results. */
@Component({
  selector: 'app-lab-load-tests',
  imports: [FormsModule, DatePipe, DecimalPipe, StatusComponent],
  templateUrl: './load-tests.html',
})
export class LabLoadTests {
  private readonly api = inject(ApiService);

  protected readonly overview = new Polled<LoadTestOverviewDto>(() => this.api.getLoadTests(), POLL_MS, inject(DestroyRef));
  protected readonly loadError = computed(() => (this.overview.error() ? ApiError.from(this.overview.error()) : null));
  protected readonly modeAction = new Action();
  protected readonly limitsAction = new Action();
  protected readonly startAction = new Action();
  protected readonly stopAction = new Action();

  protected readonly mode = computed(() => this.overview.value()?.mode ?? null);
  // @BR-admin-load-test-017
  protected readonly running = computed(() => this.overview.value()?.tests.find((t) => t.isActive) ?? null);
  protected readonly results = computed(() => this.overview.value()?.tests.filter((t) => !t.isActive) ?? []);
  protected readonly canEditLimits = computed(() => {
    const state = this.mode()?.state;
    return (state === 'On' || state === 'Incomplete') && !this.running();
  });

  /** The limits being edited, or null while the table just shows the current ones. */
  protected readonly draft = signal<HardwareLimitDto[] | null>(null);
  /** The id of the load test whose details are shown. */
  protected readonly openResult = signal<number | null>(null);
  protected form = { targetRate: 50, durationMinutes: 5 };

  protected async setMode(enabled: boolean): Promise<void> {
    this.draft.set(null);
    await this.modeAction.run(() => this.api.setLoadTestMode(enabled));
    await this.overview.refresh();
  }

  protected editLimits(): void {
    this.draft.set((this.mode()?.limits ?? []).map((limit) => ({ ...limit })));
  }

  protected async saveLimits(): Promise<void> {
    const current = this.mode()?.limits ?? [];
    const changed = (this.draft() ?? []).filter((limit) => {
      const before = current.find((c) => c.name === limit.name);
      return before?.cpus !== limit.cpus || before?.memoryMb !== limit.memoryMb;
    });
    // While something is wrong, the same limits can be applied again.
    const limits = this.mode()?.state === 'Incomplete' ? (this.draft() ?? []) : changed;
    if (limits.length > 0) {
      await this.limitsAction.run(() => this.api.setHardwareLimits(limits));
      if (this.limitsAction.error()) return;
    }
    this.draft.set(null);
    await this.overview.refresh();
  }

  protected async start(): Promise<void> {
    await this.startAction.run(() => this.api.startLoadTest(this.form));
    await this.overview.refresh();
  }

  protected async stop(id: number): Promise<void> {
    await this.stopAction.run(() => this.api.stopLoadTest(id));
    await this.overview.refresh();
  }

  protected toggleResult(id: number): void {
    this.openResult.update((opened) => (opened === id ? null : id));
  }

  protected label(name: string): string {
    return SERVICE_LABELS[name] ?? name;
  }

  protected duration(seconds: number): string {
    const minutes = Math.floor(seconds / 60);
    return `${minutes}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
  }
}
