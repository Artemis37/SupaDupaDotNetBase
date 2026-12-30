import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { BaseUrls, ConfigService } from '../../core/config.service';
import { ServiceName } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';

/** Where the browser finds each service. */
@Component({
  selector: 'app-addresses-page',
  imports: [FormsModule, StatusComponent],
  template: `
    <header class="page-head"><h1>Service addresses</h1></header>
    <section class="card">
      <p class="muted">The defaults go through the web server of this page to <code>http://localhost:5101</code> to <code>5107</code>.
        A service can also be called directly, for example at <code>https://localhost:7102</code>.</p>
      <form class="fields" (ngSubmit)="save()">
        @for (s of services; track s.name) {
          <label>{{ s.label }} <input [name]="s.name" [(ngModel)]="urls[s.name]" /></label>
        }
        <div class="button-row">
          <button type="submit">Save</button>
          <button type="button" class="btn-secondary" (click)="reset()">Use the defaults</button>
        </div>
      </form>
      <app-status [action]="action" />
    </section>
  `,
})
export class AddressesPage {
  private readonly config = inject(ConfigService);

  protected readonly services: { name: ServiceName; label: string }[] = [
    { name: 'identity', label: 'Identity' },
    { name: 'manufacturer', label: 'Manufacturer' },
    { name: 'agency', label: 'Agency' },
    { name: 'sync', label: 'Sync' },
    { name: 'sales', label: 'Sales' },
    { name: 'payment', label: 'Payment' },
    { name: 'loadtest', label: 'Load test' },
  ];
  protected urls: BaseUrls = { ...this.config.baseUrls() };
  protected readonly action = new Action();

  save(): void {
    this.config.save(this.urls);
    this.action.success.set('Saved.');
  }

  reset(): void {
    this.config.reset();
    this.urls = { ...this.config.baseUrls() };
    this.action.success.set('The defaults are back.');
  }
}
