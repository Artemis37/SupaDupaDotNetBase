import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';

/** Adds random vehicles, as the admin. */
@Component({
  selector: 'app-lab-mock-vehicles',
  imports: [FormsModule, RouterLink, StatusComponent],
  template: `
    <form class="fields" ngNativeValidate (ngSubmit)="add()">
      <label>How many
        <input name="count" type="number" inputmode="numeric" min="1" max="10000" [(ngModel)]="count" required />
        <small class="hint">Up to 10,000 at a time.</small>
      </label>
      <app-status [action]="adding" />
      @if (adding.success()) { <p class="hint">The copy in Sync gets them with the next sync. <a routerLink="/lab/sync-and-payments">Go to vehicle sync</a></p> }
      <div class="button-row"><button type="submit" [disabled]="adding.busy()">{{ adding.busy() ? 'Adding…' : 'Add vehicles' }}</button></div>
    </form>
  `,
})
export class LabMockVehicles {
  private readonly api = inject(ApiService);

  protected count: number | null = 1000;
  protected readonly adding = new Action();

  protected async add(): Promise<void> {
    await this.adding.run(
      () => this.api.createMockVehicles(this.count!),
      (added) => `Added ${added.toLocaleString('en-US')} ${added === 1 ? 'vehicle' : 'vehicles'} to Mock Motors.`,
    );
  }
}
