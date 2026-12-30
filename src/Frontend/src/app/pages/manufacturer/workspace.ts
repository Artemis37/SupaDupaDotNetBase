import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CompanyWorkspaceComponent } from '../../shared/company-workspace';
import { Section } from '../../shared/sections';
import { ManufacturerProfile, ProfileForm } from './profile';

@Component({
  selector: 'app-manufacturer-workspace',
  imports: [FormsModule, CompanyWorkspaceComponent],
  providers: [ManufacturerProfile],
  template: `
    <app-company-workspace [profile]="profile" [sections]="sections" [form]="form"
      intro="Agencies see this name when they look for vehicles. After this you can add your models and vehicles.">
      <label>Company name <input [(ngModel)]="form.name" required minlength="2" maxlength="200" autocomplete="organization" /></label>
      <label>Country (optional) <input [(ngModel)]="form.country" maxlength="100" autocomplete="country-name" /></label>
    </app-company-workspace>
  `,
})
export class ManufacturerWorkspace {
  protected readonly profile = inject(ManufacturerProfile);
  protected readonly sections: Section[] = [
    { path: 'vehicles', label: 'Vehicles' },
    { path: 'models', label: 'Models' },
    { path: 'buy-requests', label: 'Buy requests' },
    { path: 'company', label: 'Company' },
  ];
  protected readonly form: ProfileForm = { name: '', country: '' };
}
