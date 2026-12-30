import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SessionService } from '../../core/session.service';
import { returnFocus } from '../../shared/focus';
import { SignInComponent } from '../../shared/sign-in';
import { DashboardFigures } from './figures';

// @BR-dashboard-001 @ADR-dashboard-006
/** Figures across all companies. It has no account of its own: any valid login will do, because all see the same. */
@Component({
  selector: 'app-dashboard-page',
  imports: [RouterLink, SignInComponent, DashboardFigures],
  host: { 'data-area': 'dashboard' },
  template: `
    <header class="area-head">
      <div>
        <h1 class="area-name">Dashboard</h1>
        <div class="muted small">All agencies and manufacturers</div>
      </div>
    </header>
    <!-- Made anew for another login, for example when a service no longer accepts this one. -->
    @for (login of [token()]; track login) {
      @if (login) {
        <app-dashboard-figures />
      } @else {
        <section class="card narrow">
          <h2>Log in</h2>
          <p class="muted">Every account can see the dashboard. Log in with yours.</p>
          <app-sign-in (done)="focusContent()" />
          <p class="hint">No account yet? Register in <a routerLink="/manufacturer">Manufacturer</a> or <a routerLink="/agency">Agency</a>.</p>
        </section>
      }
    }
  `,
})
export class DashboardPage {
  private readonly session = inject(SessionService);
  protected readonly token = computed(() => this.session.anyValid()?.token ?? null);

  protected focusContent(): void {
    setTimeout(() => returnFocus(null));
  }
}
