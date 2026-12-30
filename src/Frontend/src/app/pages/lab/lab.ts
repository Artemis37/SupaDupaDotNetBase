import { Component } from '@angular/core';
import { Section, SectionsComponent } from '../../shared/sections';

/** The Lab has no account of its own. A section that needs one shows its own area. */
@Component({
  selector: 'app-lab-page',
  imports: [SectionsComponent],
  host: { 'data-area': 'lab' },
  template: `
    <header class="area-head">
      <div>
        <div class="area-name">Lab</div>
        <div class="muted small">Demo data, simulations and load tests</div>
      </div>
    </header>
    <app-sections [sections]="sections" />
  `,
})
export class LabPage {
  protected readonly sections: Section[] = [
    { path: 'demo-data', label: 'Demo data' },
    { path: 'sync-and-payments', label: 'Sync and payments' },
    { path: 'load-tests', label: 'Load tests' },
    { path: 'sale', label: 'Sale across services' },
    { path: 'addresses', label: 'Service addresses' },
  ];
}
