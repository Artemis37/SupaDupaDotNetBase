import { NgComponentOutlet } from '@angular/common';
import { Component, computed, inject, Injector, input, signal, Type, WritableSignal } from '@angular/core';
import { Area, AREA_ROLE } from '../core/accounts';
import { ApiService, provideApi } from '../core/api.service';
import { SessionService } from '../core/session.service';
import { AccountMenuComponent } from './account-menu';
import { returnFocus } from './focus';
import { SignInComponent } from './sign-in';
import { Toasts, ToastsComponent } from './toasts';

// @ADR-platform-ui-001 @BR-platform-ui-022
/** The content for one account. A new one is made for every account, with its own API client and messages. */
@Component({
  selector: 'app-area-content',
  imports: [NgComponentOutlet, ToastsComponent],
  providers: [Toasts],
  template: `
    <ng-container *ngComponentOutlet="content(); injector: injector" />
    <app-toasts />
  `,
})
export class AreaContentComponent {
  readonly content = input.required<Type<unknown>>();
  protected readonly injector = Injector.create({ providers: [provideApi(inject(AreaComponent).area())], parent: inject(Injector) });

  constructor() {
    this.injector.get(ApiService); // made now, while the account it belongs to is certain
  }
}

/** The `data` of a route that shows an area. */
export interface AreaData {
  area: Area;
  title: string;
  content: Type<unknown>;
}

/**
 * An area with its own account: a header with the account menu, and `content` once there is a valid login.
 * Routes use it as their component, with an AreaData. Child routes belong in a `<router-outlet>` inside `content`.
 * A page can also have one in a card, with `inCard`. What it says about itself (`<ng-content>`) then shows without a login too.
 */
@Component({
  selector: 'app-area',
  imports: [AccountMenuComponent, SignInComponent, AreaContentComponent],
  host: { '[attr.data-area]': "isLab() ? 'lab' : area()" },
  template: `
    <header [class]="inCard() ? 'card-head' : 'area-head'">
      @if (inCard()) {
        <div>
          <h2>{{ title() }}</h2>
          <div class="muted small">{{ canRegister() ? 'Uses an ' + role() + ' account' : 'Uses the ' + role() + ' account' }}</div>
        </div>
      } @else if (isLab()) {
        <h1>{{ title() }}</h1>
      } @else {
        <div>
          <div class="area-name">{{ company()() ?? title() }}</div>
          @if (company()()) { <div class="muted small">{{ title() }}</div> }
        </div>
      }
      <app-account-menu [area]="area()" />
    </header>
    <ng-content />

    <!-- @BR-platform-ui-022: everything below is made anew when the account or its login changes. -->
    @for (key of [key()]; track key) {
      @if (loggedIn()) {
        <app-area-content [content]="content()" />
      } @else {
        <!-- @BR-platform-ui-020 -->
        <section [class]="inCard() ? '' : 'card narrow'">
          @if (!inCard()) { <h2>{{ account() ? 'Log in again' : 'Log in' }}</h2> }
          @if (account(); as a) {
            <p>The login of <strong>{{ a.username }}</strong> has expired. Log in again to continue.</p>
          } @else if (inCard()) {
            <p>Log in to use this.</p>
          } @else {
            <p class="muted">{{ canRegister() ? 'This area needs an account with the role ' + role() + '.' : 'This needs the ' + role() + ' account.' }}</p>
          }
          @if (others().length > 0) {
            <div class="sign-in-known">
              <span class="muted small">Already logged in</span>
              @for (s of others(); track s.username) {
                <button type="button" class="btn-secondary" (click)="use(s.username)">Continue as {{ s.username }}</button>
              }
            </div>
          }
          <app-sign-in [area]="area()" [username]="account()?.username ?? ''" (done)="focusContent()" />
        </section>
      }
    }
  `,
})
export class AreaComponent {
  readonly area = input.required<Area>();
  readonly title = input.required<string>();
  readonly content = input.required<Type<unknown>>();
  readonly inCard = input(false);

  private readonly session = inject(SessionService);

  protected readonly isLab = computed(() => this.area().startsWith('lab'));
  protected readonly role = computed(() => AREA_ROLE[this.area()].toLowerCase());
  protected readonly canRegister = computed(() => this.role() !== 'admin');

  // @BR-platform-ui-017
  protected readonly account = computed(() => this.session.selected(this.area()));
  protected readonly loggedIn = computed(() => {
    const account = this.account();
    return account !== null && !this.session.isExpired(account);
  });
  protected readonly others = computed(() =>
    this.session.accounts(AREA_ROLE[this.area()]).filter((s) => s !== this.account() && !this.session.isExpired(s)),
  );
  protected readonly key = computed(() => `${this.account()?.username} ${this.account()?.token} ${this.loggedIn()}`);

  /** A new signal for each account, so that the content of a previous one can only write to its own. */
  readonly company = computed(() => {
    this.key();
    return signal<string | null>(null);
  });

  protected use(username: string): void {
    this.session.select(this.area(), username);
    this.focusContent();
  }

  protected focusContent(): void {
    setTimeout(() => returnFocus(null));
  }
}

/** For the content of an area: set it to show the company's name in the header. Call it while the content is created. */
export function injectCompanyName(): WritableSignal<string | null> {
  return inject(AreaComponent).company();
}
