import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AccountRole } from '../core/models';
import { SessionService } from '../core/session.service';

/** Renders its content only when the active session has the given role; otherwise says what to do. */
@Component({
  selector: 'app-role-guard',
  imports: [RouterLink],
  template: `
    @if (allowed()) {
      <ng-content />
    } @else {
      <div class="card notice">
        @if (session.active(); as s) {
          <p>The active account <strong>{{ s.username }}</strong> is a <strong>{{ s.role }}</strong>.
            This page needs a <strong>{{ role() }}</strong> account.</p>
        } @else {
          <p>You're not logged in. This page needs a <strong>{{ role() }}</strong> account.</p>
        }
        <p><a routerLink="/account">Register or log in</a>, or switch account in the header.</p>
      </div>
    }
  `,
})
export class RoleGuardComponent {
  protected readonly session = inject(SessionService);
  readonly role = input.required<AccountRole>();
  protected readonly allowed = computed(() => this.session.active()?.role === this.role());
}
