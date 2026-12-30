import { Component, inject, signal } from '@angular/core';
import { ApiFactory, ApiService } from '../../core/api.service';
import { AccountRole } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';
import { randomVin } from '../../shared/vin';

const DEMO_PASSWORD = 'Password@1';

/** Makes a manufacturer and an agency with something to sell. Needs no login. */
@Component({
  selector: 'app-demo-data-page',
  imports: [StatusComponent],
  template: `
    <header class="page-head"><h1>Demo data</h1></header>
    <section class="card">
      <h2>Manufacturer and agency</h2>
      <p class="muted">Makes a new manufacturer and a new agency with their profiles, a model with a variant, three vehicles and a customer.
        Both get the password <code>{{ password }}</code>.</p>
      <button type="button" (click)="makePair()" [disabled]="action.busy()">{{ action.busy() ? 'Making demo data…' : 'Make demo data' }}</button>
      @if (steps().length) {
        <ul class="steps">
          @for (step of steps(); track $index) { <li>{{ step }}</li> }
        </ul>
      }
      <app-status [action]="action" />
    </section>
  `,
})
export class DemoDataPage {
  private readonly apis = inject(ApiFactory);
  private readonly session = inject(SessionService);

  protected readonly password = DEMO_PASSWORD;
  protected readonly action = new Action();
  protected readonly steps = signal<string[]>([]);

  async makePair(): Promise<void> {
    this.steps.set([]);
    const step = (line: string) => this.steps.update((lines) => [...lines, line]);
    const suffix = Math.random().toString(36).slice(2, 7);

    await this.action.run(async () => {
      const manufacturer = await this.newAccount(`mfr-${suffix}`, 'Manufacturer');
      step(`Registered mfr-${suffix}`);
      await manufacturer.createManufacturer({ name: `Demo Motors ${suffix}`, country: 'Japan' });
      const modelId = await manufacturer.createModel({ name: 'Roadster', type: 'Car' });
      const variantId = await manufacturer.createVariant(modelId, { name: 'Sport', price: 25000 });
      for (const color of ['Red', 'Blue', 'Black']) {
        await manufacturer.createVehicle({ variantId, vin: randomVin(), color });
      }
      step(`Made Demo Motors ${suffix} with the model Roadster and 3 vehicles`);

      const agency = await this.newAccount(`agency-${suffix}`, 'Agency');
      step(`Registered agency-${suffix}`);
      await agency.createAgency({ name: `Demo Agency ${suffix}`, address: '1 Main Street' });
      await agency.createCustomer({ fullName: 'Jane Buyer', email: 'jane@example.com', phoneNumber: '+1 555 0100' });
      step(`Made Demo Agency ${suffix} with the customer Jane Buyer`);
    }, 'Done. Both accounts are in the account menus. An area that already has an account keeps it.');
  }

  /** Registers an account, adds it to this browser and gives the API client that works as it. */
  private async newAccount(username: string, role: AccountRole): Promise<ApiService> {
    const guest = this.apis.for(null);
    await guest.register({ username, password: DEMO_PASSWORD, confirmPassword: DEMO_PASSWORD, role });
    const login = await guest.login({ username, password: DEMO_PASSWORD });
    this.session.add(username, login);
    return this.apis.for(login.token);
  }
}
