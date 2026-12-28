import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { HardwareLimitDto, LoadTestOverviewDto } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';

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
  selector: 'app-load-tests',
  imports: [FormsModule, DatePipe, DecimalPipe, StatusComponent],
  templateUrl: './load-tests.html',
})
export class LoadTestsComponent {
  private readonly api = inject(ApiService);

  protected readonly overview = signal<LoadTestOverviewDto | null>(null);
  protected readonly loadAction = new Action();
  protected readonly modeAction = new Action();
  protected readonly limitsAction = new Action();
  protected readonly startAction = new Action();
  protected readonly stopAction = new Action();

  protected readonly mode = computed(() => this.overview()?.mode ?? null);
  // @BR-admin-load-test-017
  protected readonly running = computed(() => this.overview()?.tests.find((t) => t.isActive) ?? null);
  protected readonly results = computed(() => this.overview()?.tests.filter((t) => !t.isActive) ?? []);
  protected readonly canEditLimits = computed(() => {
    const state = this.mode()?.state;
    return (state === 'On' || state === 'Incomplete') && !this.running();
  });

  /** The limits being edited, or null while the table just shows the current ones. */
  protected readonly draft = signal<HardwareLimitDto[] | null>(null);
  protected readonly openResult = signal<number | null>(null);
  protected readonly opened = computed(() => this.results().find((t) => t.id === this.openResult()) ?? null);
  protected form = { targetRate: 50, durationMinutes: 5 };

  /** Counts the requests, so an older answer never replaces a newer one. */
  private loads = 0;

  constructor() {
    void this.load();
    const timer = setInterval(() => {
      if (!document.hidden && !this.loadAction.busy()) void this.load();
    }, POLL_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  async load(): Promise<void> {
    const load = ++this.loads;
    const overview = await this.loadAction.run(() => this.api.getLoadTests());
    if (overview && load === this.loads) this.overview.set(overview);
  }

  async setMode(enabled: boolean): Promise<void> {
    this.draft.set(null);
    await this.modeAction.run(() => this.api.setLoadTestMode(enabled));
    await this.load();
  }

  editLimits(): void {
    this.draft.set((this.mode()?.limits ?? []).map((limit) => ({ ...limit })));
  }

  async saveLimits(): Promise<void> {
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
    await this.load();
  }

  async start(): Promise<void> {
    await this.startAction.run(() => this.api.startLoadTest(this.form));
    await this.load();
  }

  async stop(id: number): Promise<void> {
    await this.stopAction.run(() => this.api.stopLoadTest(id));
    await this.load();
  }

  toggleResult(id: number): void {
    this.openResult.set(this.openResult() === id ? null : id);
  }

  protected label(name: string): string {
    return SERVICE_LABELS[name] ?? name;
  }

  protected duration(seconds: number): string {
    const minutes = Math.floor(seconds / 60);
    return `${minutes}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
  }
}
