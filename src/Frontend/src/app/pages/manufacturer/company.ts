import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DialogComponent } from '../../shared/dialog';
import { Toasts } from '../../shared/toasts';
import { ManufacturerProfile, ProfileForm } from './profile';

@Component({
  selector: 'app-manufacturer-company',
  imports: [FormsModule, DatePipe, DialogComponent],
  template: `
    <header class="page-head">
      <h1>Company</h1>
      <button type="button" (click)="edit()">Edit</button>
    </header>
    @if (profile.current(); as p) {
      <section class="card">
        <dl class="facts">
          <dt>Name</dt><dd>{{ p.name }}</dd>
          <dt>Country</dt><dd>{{ p.country || 'Not given' }}</dd>
          <dt>Set up on</dt><dd>{{ p.createdAt | date: 'mediumDate' }}</dd>
        </dl>
      </section>
    }

    @if (editing(); as form) {
      <app-dialog title="Edit company" submitLabel="Save" [action]="profile.saving" (submitted)="save(form)" (closed)="editing.set(null)">
        <label>Company name <input [(ngModel)]="form.name" required minlength="2" maxlength="200" /></label>
        <label>Country (optional) <input [(ngModel)]="form.country" maxlength="100" /></label>
      </app-dialog>
    }
  `,
})
export class ManufacturerCompany {
  protected readonly profile = inject(ManufacturerProfile);
  protected readonly editing = signal<ProfileForm | null>(null);

  private readonly toasts = inject(Toasts);

  protected edit(): void {
    const profile = this.profile.current();
    if (profile) this.editing.set({ name: profile.name, country: profile.country ?? '' });
  }

  protected async save(form: ProfileForm): Promise<void> {
    if (!(await this.profile.save(form))) return;
    this.editing.set(null);
    this.toasts.show('Company saved.');
  }
}
