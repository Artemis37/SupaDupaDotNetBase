import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { BaseUrls, ConfigService } from '../../core/config.service';
import { ServiceName } from '../../core/models';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';

/** Where the browser finds each service. Needs no login. */
@Component({
  selector: 'app-addresses-page',
  imports: [FormsModule, StatusComponent],
  template: `
    <header class="page-head"><h1>Service addresses</h1></header>
    <section class="card">
      <p>The default addresses go through the web server of this page, to the ports 5101 to 5107 on this computer.
        A service can also be called directly, for example at <code>https://localhost:7102</code>. This browser remembers the addresses.</p>
      <form class="fields wide" ngNativeValidate (ngSubmit)="save()">
        <div class="field-row">
          @for (s of services; track s.name) {
            <label>{{ s.label }}
              <input [name]="s.name" [(ngModel)]="urls[s.name]" required pattern="(/|https?://).+" title="Starts with http://, https:// or /."
                autocomplete="off" autocapitalize="none" spellcheck="false" />
            </label>
          }
        </div>
        <app-status [action]="saving" />
        <div class="button-row">
          <button type="submit">Save</button>
          <button type="button" class="btn-secondary" (click)="reset()">Use the defaults</button>
        </div>
      </form>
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
  protected readonly saving = new Action();

  protected save(): void {
    this.config.save(this.urls);
    this.saving.success.set('Saved. All areas use these addresses now.');
  }

  protected reset(): void {
    this.config.reset();
    this.urls = { ...this.config.baseUrls() };
    this.saving.success.set('The default addresses are back.');
  }
}
