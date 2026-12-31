import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiError, ApiService } from '../../core/api.service';
import { WipedService } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { ConfirmComponent } from '../../shared/confirm';
import { StatusComponent } from '../../shared/status';

/** Identity first, so that nobody logs in anymore. Sync last, so that it can't copy vehicles that are about to go. */
const SERVICES: { name: WipedService; label: string }[] = [
  { name: 'identity', label: 'Identity' },
  { name: 'manufacturer', label: 'Manufacturer' },
  { name: 'agency', label: 'Agency' },
  { name: 'sales', label: 'Sales' },
  { name: 'payment', label: 'Payment' },
  { name: 'sync', label: 'Sync' },
];

/** Empties the databases of all services, as the admin. */
@Component({
  selector: 'app-lab-wipe',
  imports: [FormsModule, ConfirmComponent, StatusComponent],
  template: `
    @if (!asking()) { <app-status [action]="wiping" /> }
    <div class="button-row"><button type="button" class="btn-danger-solid" (click)="open()">Wipe all data</button></div>

    <!-- @BR-main-control-003 -->
    @if (asking()) {
      <app-confirm title="Wipe all data?" confirmLabel="Wipe all data" busyLabel="Wiping…" [action]="wiping" (confirmed)="wipe()" (closed)="asking.set(false)">
        <p><strong>This can't be undone.</strong> It deletes every account (also the admin accounts made here), manufacturer, agency, vehicle, customer, order and payment, and the vehicle copies in Sync.</p>
        <p>The admin from the settings, the results of earlier load tests and the monitoring data stay.</p>
        <label>Wipe password <input type="password" [(ngModel)]="password" required autocomplete="off" /></label>
      </app-confirm>
    }
  `,
})
export class LabWipe {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionService);

  protected readonly asking = signal(false);
  protected readonly wiping = new Action();
  protected password = '';

  protected open(): void {
    this.password = '';
    this.wiping.success.set(null);
    this.asking.set(true);
  }

  protected async wipe(): Promise<void> {
    await this.wiping.run(() => this.wipeAll(this.password), 'All data is deleted. You can start a load test or make new data.');
    if (!this.wiping.error()) this.asking.set(false);
  }

  // @ADR-main-control-001
  private async wipeAll(password: string): Promise<void> {
    await this.checkNoLoadTest();

    const done: string[] = [];
    for (const service of SERVICES) {
      try {
        await this.api.wipe(service.name, password);
      } catch (error) {
        if (done.length === 0) throw error;
        throw new ApiError(`${ApiError.from(error).message} Already wiped: ${done.join(', ')}. Wipe again to delete the rest.`, 0);
      }
      done.push(service.label);
      if (service.name === 'identity') this.session.forgetWiped();
    }
  }

  // @BR-main-control-005
  private async checkNoLoadTest(): Promise<void> {
    if (await this.loadTestRuns()) throw new Error('A load test is running. Stop it under Load tests first. Nothing was deleted.');
  }

  private async loadTestRuns(): Promise<boolean> {
    try {
      return (await this.api.getLoadTests()).tests.some((test) => test.isActive);
    } catch (error) {
      // The service that runs load tests isn't started, so there is none to disturb.
      if (error instanceof ApiError && error.unreachable) return false;
      throw error;
    }
  }
}
