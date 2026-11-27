import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { BaseUrls, ConfigService } from '../../core/config.service';
import { AccountRole, LoginRequest, RegisterRequest } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { StatusComponent } from '../../shared/status';
import { randomVin } from '../../shared/vin';

const DEMO_PASSWORD = 'Password@1';

@Component({
  selector: 'app-account-page',
  imports: [FormsModule, DatePipe, StatusComponent],
  templateUrl: './account.html',
})
export class AccountPage {
  private readonly api = inject(ApiService);
  protected readonly session = inject(SessionService);
  protected readonly config = inject(ConfigService);

  protected readonly roles: AccountRole[] = ['Manufacturer', 'Agency'];

  protected register: RegisterRequest = { username: '', password: '', confirmPassword: '', role: 'Manufacturer' };
  protected readonly registerAction = new Action();

  protected login: LoginRequest = { username: '', password: '' };
  protected readonly loginAction = new Action();

  protected urls: BaseUrls = { ...this.config.baseUrls() };
  protected readonly settingsAction = new Action();

  protected readonly seedAction = new Action();
  protected readonly seedLog = signal<string[]>([]);

  async submitRegister(): Promise<void> {
    const result = await this.registerAction.run(
      () => this.api.register(this.register),
      (r) => `Registered ${r.username} (${r.role}, tenant ${r.tenantId}). Now log in.`,
    );
    if (result) {
      this.login = { username: this.register.username, password: this.register.password };
    }
  }

  async submitLogin(): Promise<void> {
    const username = this.login.username;
    await this.loginAction.run(async () => {
      const response = await this.api.login(this.login);
      this.session.add(username, response);
      return response;
    }, (r) => `Logged in as ${username.toLowerCase()} (${r.role}). It's now the active account.`);
  }

  saveUrls(): void {
    this.config.save(this.urls);
    this.settingsAction.success.set('Saved.');
  }

  resetUrls(): void {
    this.config.reset();
    this.urls = { ...this.config.baseUrls() };
    this.settingsAction.success.set('Reset to the dev proxy.');
  }

  /**
   * Registers a fresh manufacturer and agency, creates both profiles, a model with a variant
   * and three vehicles, so the catalog has something to import. Leaves the agency active.
   */
  async seedDemo(): Promise<void> {
    this.seedLog.set([]);
    const step = (line: string) => this.seedLog.update((l) => [...l, line]);
    const suffix = Math.random().toString(36).slice(2, 7);

    await this.seedAction.run(async () => {
      const mfr = `mfr-${suffix}`;
      const agency = `agency-${suffix}`;

      for (const [username, role] of [[mfr, 'Manufacturer'], [agency, 'Agency']] as const) {
        await this.api.register({ username, password: DEMO_PASSWORD, confirmPassword: DEMO_PASSWORD, role });
        step(`Registered ${username} (${role})`);
      }

      this.session.add(mfr, await this.api.login({ username: mfr, password: DEMO_PASSWORD }));
      await this.api.createManufacturer({ name: `Demo Motors ${suffix}`, country: 'Japan' });
      const modelId = await this.api.createModel({ name: 'Roadster', type: 'Car' });
      const variantId = await this.api.createVariant(modelId, { name: 'Sport', price: 25000 });
      for (const color of ['Red', 'Blue', 'Black']) {
        await this.api.createVehicle({ variantId, vin: randomVin(), color });
      }
      step(`Created Demo Motors ${suffix}: model #${modelId}, variant #${variantId}, 3 vehicles`);

      this.session.add(agency, await this.api.login({ username: agency, password: DEMO_PASSWORD }));
      await this.api.createAgency({ name: `Demo Agency ${suffix}`, address: '1 Main Street' });
      await this.api.createCustomer({ fullName: 'Jane Buyer', email: 'jane@example.com', phoneNumber: '+1 555 0100' });
      step(`Created Demo Agency ${suffix} with a customer`);
    }, `Done. Both accounts use password ${DEMO_PASSWORD}; ${'agency-' + suffix} is now active — open the Agency page to import.`);
  }
}
