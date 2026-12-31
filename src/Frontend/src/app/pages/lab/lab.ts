import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { returnFocus } from '../../shared/focus';
import { Section, SectionsComponent } from '../../shared/sections';
import { LabAccess } from './lab-access';

// @BR-platform-ui-023
/**
 * Everything that generates data, simulates behaviour or puts load on the services, behind one password.
 * The Lab has no account of its own: what needs one shows its own area, for the admin or for an agency.
 */
@Component({
  selector: 'app-lab-page',
  imports: [FormsModule, SectionsComponent],
  host: { 'data-area': 'lab' },
  template: `
    <header class="area-head">
      <div>
        <div class="area-name">Lab</div>
        <div class="muted small">Test data, simulations and load tests</div>
      </div>
      @if (access.unlocked()) { <button type="button" class="btn-small btn-secondary" (click)="access.lock()">Lock the Lab</button> }
    </header>
    @if (access.unlocked()) {
      <app-sections [sections]="sections" />
    } @else {
      <section class="card narrow">
        <h1>Open the Lab</h1>
        <p class="muted">The Lab can change and delete all data, so it needs a password.</p>
        <form class="fields" ngNativeValidate (ngSubmit)="unlock()">
          <label>Lab password <input name="labPassword" type="password" [(ngModel)]="password" required autocomplete="off" /></label>
          @if (wrong()) { <div class="alert alert-error" role="alert">The Lab password is wrong.</div> }
          <button type="submit">Open the Lab</button>
        </form>
      </section>
    }
  `,
})
export class LabPage {
  protected readonly access = inject(LabAccess);
  protected readonly wrong = signal(false);
  protected password = '';

  protected readonly sections: Section[] = [
    { path: 'main-control', label: 'Main control' },
    { path: 'sync-and-payments', label: 'Sync and payments' },
    { path: 'load-tests', label: 'Load tests' },
    { path: 'sale', label: 'Sale across services' },
    { path: 'addresses', label: 'Service addresses' },
  ];

  protected unlock(): void {
    this.wrong.set(!this.access.unlock(this.password));
    if (this.wrong()) return;
    this.password = '';
    setTimeout(() => returnFocus(null));
  }
}
