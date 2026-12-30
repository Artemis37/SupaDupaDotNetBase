import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CompanyWorkspaceComponent } from '../../shared/company-workspace';
import { Section } from '../../shared/sections';
import { AgencyProfile, ProfileForm } from './profile';

@Component({
  selector: 'app-agency-workspace',
  imports: [FormsModule, CompanyWorkspaceComponent],
  providers: [AgencyProfile],
  template: `
    <app-company-workspace [profile]="profile" [sections]="sections" [form]="form"
      intro="Start with the name of your agency. After this you can buy vehicles and sell them to your customers.">
      <label>Company name <input [(ngModel)]="form.name" required minlength="2" maxlength="200" autocomplete="organization" /></label>
      <label>Address (optional) <input [(ngModel)]="form.address" maxlength="300" autocomplete="street-address" /></label>
    </app-company-workspace>
  `,
})
export class AgencyWorkspace {
  protected readonly profile = inject(AgencyProfile);
  protected readonly sections: Section[] = [
    { path: 'inventory', label: 'Inventory' },
    { path: 'buy-vehicles', label: 'Buy vehicles' },
    { path: 'customers', label: 'Customers' },
    { path: 'orders', label: 'Orders' },
    { path: 'transactions', label: 'Transactions' },
    { path: 'company', label: 'Company' },
  ];
  protected readonly form: ProfileForm = { name: '', address: '' };
}
