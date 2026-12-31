import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Area } from '../../core/accounts';
import { ApiFactory, ApiService } from '../../core/api.service';
import { AccountRole } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { AreaComponent } from '../../shared/area';
import { StatusComponent } from '../../shared/status';
import { LabAdminAccounts } from './admin-accounts';
import { LabImportById } from './import-by-id';
import { LabMockVehicles } from './mock-vehicles';
import { randomVin } from './vin';
import { LabWipe } from './wipe';

const DEMO_PASSWORD = 'Password@1';

// @BR-main-control-007
/**
 * Three ways to get data, the admin accounts, and the way to get rid of everything.
 * Demo data and the admin accounts need no login, the others have the account of their own card.
 */
@Component({
  selector: 'app-main-control-page',
  imports: [RouterLink, AreaComponent, StatusComponent, LabAdminAccounts],
  templateUrl: './main-control.html',
})
export class MainControlPage {
  private readonly apis = inject(ApiFactory);
  private readonly session = inject(SessionService);

  protected readonly mockVehicles = LabMockVehicles;
  protected readonly importById = LabImportById;
  protected readonly wipe = LabWipe;

  protected readonly password = DEMO_PASSWORD;
  protected readonly making = new Action();
  protected readonly steps = signal<string[]>([]);
  /** The usernames of the pair that was just made. */
  protected readonly pair = signal<{ manufacturer: string; agency: string } | null>(null);
  /** The result of the last pair is gone once its accounts are: after a wipe, or when they are forgotten. */
  protected readonly showsResult = computed(() => {
    const manufacturer = this.pair()?.manufacturer;
    return !manufacturer || this.session.accounts('Manufacturer').some((account) => account.username === manufacturer);
  });

  // @BR-platform-ui-024
  protected async makePair(): Promise<void> {
    this.steps.set([]);
    this.pair.set(null);
    const suffix = Math.random().toString(36).slice(2, 7);
    const pair = { manufacturer: `mfr-${suffix}`, agency: `agency-${suffix}` };

    await this.making.run(async () => {
      const manufacturer = await this.newAccount(pair.manufacturer, 'Manufacturer');
      await manufacturer.createManufacturer({ name: `Demo Motors ${suffix}`, country: 'Japan' });
      this.finished(`Set up the company Demo Motors ${suffix}`);
      const modelId = await manufacturer.createModel({ name: 'Roadster', type: 'Car' });
      this.finished('Added the model Roadster');
      const variantId = await manufacturer.createVariant(modelId, { name: 'Sport', price: 25000 });
      this.finished('Added the variant Sport for $25,000');
      for (const color of ['Red', 'Blue', 'Black']) {
        const id = await manufacturer.createVehicle({ variantId, vin: randomVin(), color });
        this.finished(`Added a vehicle: ${color}, id ${id}`);
      }

      const agency = await this.newAccount(pair.agency, 'Agency');
      await agency.createAgency({ name: `Demo Agency ${suffix}`, address: '1 Main Street' });
      this.finished(`Set up the company Demo Agency ${suffix}`);
      await agency.createCustomer({ fullName: 'Jane Buyer', email: 'jane@example.com', phoneNumber: '+1 555 0100' });
      this.finished('Added the customer Jane Buyer');
      this.pair.set(pair);
    }, 'Demo data is ready. Both accounts are in the account menus. An area that already has an account keeps it.');
  }

  /** The user asks for this account, so it replaces the one the area has. */
  protected use(area: Area, username: string): void {
    this.session.select(area, username);
  }

  /** Registers an account, adds it to this browser and gives the API client that works as it. */
  private async newAccount(username: string, role: AccountRole): Promise<ApiService> {
    const guest = this.apis.for(null);
    await guest.register({ username, password: DEMO_PASSWORD, confirmPassword: DEMO_PASSWORD, role });
    this.finished(`Registered ${username} with the password ${DEMO_PASSWORD}`);
    const login = await guest.login({ username, password: DEMO_PASSWORD });
    this.session.add(username, login);
    return this.apis.for(login.token);
  }

  private finished(step: string): void {
    this.steps.update((steps) => [...steps, step]);
  }
}
