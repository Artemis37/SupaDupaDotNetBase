import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { returnFocus } from '../../shared/focus';
import { Section, SectionsComponent } from '../../shared/sections';
import { StatusComponent } from '../../shared/status';
import { Toasts } from '../../shared/toasts';
import { ManufacturerProfile, ProfileForm } from './profile';

/** What a manufacturer sees once logged in: the profile to fill in first, then the sections and the open one. */
@Component({
  selector: 'app-manufacturer-workspace',
  imports: [FormsModule, SectionsComponent, StatusComponent],
  providers: [ManufacturerProfile],
  template: `
    <!-- @BR-platform-ui-025: the sections are there only once there is a profile. -->
    @if (profile.current()) {
      <app-sections [sections]="sections" />
    } @else if (profile.current() === null) {
      <section class="card narrow">
        <h1>Set up your company</h1>
        <p class="muted">Agencies see this name when they look for vehicles. After this you can add your models and vehicles.</p>
        <form class="fields" ngNativeValidate (ngSubmit)="create()">
          <label>Company name <input name="name" [(ngModel)]="form.name" required minlength="2" maxlength="200" autocomplete="organization" /></label>
          <label>Country (optional) <input name="country" [(ngModel)]="form.country" maxlength="100" autocomplete="country-name" /></label>
          <app-status [action]="profile.saving" />
          <button type="submit" [disabled]="profile.saving.busy()">{{ profile.saving.busy() ? 'Saving…' : 'Continue' }}</button>
        </form>
      </section>
    } @else if (profile.loading.error(); as error) {
      <section class="card narrow" role="alert">
        <h1>Your company couldn't be loaded</h1>
        <p class="muted">{{ error.message }}</p>
        <button type="button" (click)="profile.load()">Try again</button>
      </section>
    } @else {
      <div class="empty" role="status"><p>Loading…</p></div>
    }
  `,
})
export class ManufacturerWorkspace {
  protected readonly profile = inject(ManufacturerProfile);
  private readonly toasts = inject(Toasts);

  protected readonly sections: Section[] = [
    { path: 'vehicles', label: 'Vehicles' },
    { path: 'models', label: 'Models' },
    { path: 'buy-requests', label: 'Buy requests' },
    { path: 'company', label: 'Company' },
  ];
  protected readonly form: ProfileForm = { name: '', country: '' };

  constructor() {
    void this.profile.load();
  }

  protected async create(): Promise<void> {
    if (!(await this.profile.save(this.form))) return;
    this.toasts.show(`${this.profile.current()?.name} is set up.`);
    setTimeout(() => returnFocus(null)); // the form is gone
  }
}
