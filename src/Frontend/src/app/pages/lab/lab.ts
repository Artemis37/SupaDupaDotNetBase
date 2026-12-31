import { Component } from '@angular/core';
import { Section, SectionsComponent } from '../../shared/sections';

// @BR-platform-ui-023
/**
 * Everything that generates data, simulates behaviour or puts load on the services.
 * The Lab has no account of its own: what needs one shows its own area, for the admin or for an agency.
 */
@Component({
  selector: 'app-lab-page',
  imports: [SectionsComponent],
  host: { 'data-area': 'lab' },
  template: `
    <header class="area-head">
      <div>
        <div class="area-name">Lab</div>
        <div class="muted small">Test data, simulations and load tests</div>
      </div>
    </header>
    <app-sections [sections]="sections" />
  `,
})
export class LabPage {
  protected readonly sections: Section[] = [
    { path: 'main-control', label: 'Main control' },
    { path: 'sync-and-payments', label: 'Sync and payments' },
    { path: 'load-tests', label: 'Load tests' },
    { path: 'sale', label: 'Sale across services' },
    { path: 'addresses', label: 'Service addresses' },
  ];
}
