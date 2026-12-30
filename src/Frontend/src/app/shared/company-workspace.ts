import { Component, inject, input, OnInit } from '@angular/core';
import { CompanyProfile } from './company-profile';
import { returnFocus } from './focus';
import { Section, SectionsComponent } from './sections';
import { StatusComponent } from './status';
import { Toasts } from './toasts';

/**
 * What an account of a platform sees once logged in: the profile to fill in first, then the sections and the open one.
 * The content is the fields of a new profile, bound to `form`.
 */
@Component({
  selector: 'app-company-workspace',
  imports: [SectionsComponent, StatusComponent],
  template: `
    <!-- @BR-platform-ui-025: the sections are there only once there is a profile. -->
    @if (profile().current()) {
      <app-sections [sections]="sections()" />
    } @else if (profile().current() === null) {
      <section class="card narrow">
        <h1>Set up your company</h1>
        <p class="muted">{{ intro() }}</p>
        <form class="fields" (submit)="create($event)">
          <ng-content />
          <app-status [action]="profile().saving" />
          <button type="submit" [disabled]="profile().saving.busy()">{{ profile().saving.busy() ? 'Saving…' : 'Continue' }}</button>
        </form>
      </section>
    } @else if (profile().loading.error(); as error) {
      <section class="card narrow" role="alert">
        <h1>Your company couldn't be loaded</h1>
        <p class="muted">{{ error.message }}</p>
        <button type="button" (click)="profile().load()">Try again</button>
      </section>
    } @else {
      <div class="empty" role="status"><p>Loading…</p></div>
    }
  `,
})
export class CompanyWorkspaceComponent<Form> implements OnInit {
  readonly profile = input.required<CompanyProfile<{ name: string }, Form>>();
  readonly sections = input.required<Section[]>();
  readonly intro = input.required<string>();
  readonly form = input.required<Form>();

  private readonly toasts = inject(Toasts);

  ngOnInit(): void {
    void this.profile().load();
  }

  protected async create(event: Event): Promise<void> {
    event.preventDefault();
    if (!(await this.profile().save(this.form()))) return;
    this.toasts.show(`${this.profile().current()?.name} is set up.`);
    setTimeout(() => returnFocus(null)); // the form is gone
  }
}
