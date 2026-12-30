import { Component, computed, DestroyRef, inject, input, OnInit, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Area, AREA_ROLE } from '../core/accounts';
import { ApiError, ApiFactory } from '../core/api.service';
import { SessionService } from '../core/session.service';
import { Action } from './action';
import { StatusComponent } from './status';

let nextId = 0;

/** Logs in to an account for one area, or registers a new one and logs in to it. Without an area any account can log in. */
@Component({
  selector: 'app-sign-in',
  imports: [FormsModule, StatusComponent],
  template: `
    @if (canRegister()) {
      <div class="segmented" role="group" aria-label="Log in or register">
        <button type="button" [attr.aria-pressed]="mode() === 'login'" [disabled]="action.busy()" (click)="switchTo('login')">Log in</button>
        <button type="button" [attr.aria-pressed]="mode() === 'register'" [disabled]="action.busy()" (click)="switchTo('register')">Register</button>
      </div>
    }
    <form class="fields" ngNativeValidate (ngSubmit)="submit()">
      <label>Username <input name="username" [(ngModel)]="form.username" required autocomplete="username" autocapitalize="none" spellcheck="false" /></label>
      @if (mode() === 'login') {
        <label>Password <input name="password" type="password" [(ngModel)]="form.password" required autocomplete="current-password" /></label>
      } @else {
        <label>Password <input name="newPassword" type="password" [(ngModel)]="form.password" required minlength="8" autocomplete="new-password" [attr.aria-describedby]="ruleId" /></label>
        <p class="hint" [id]="ruleId">At least 8 characters, with upper case, lower case, a digit and a symbol.</p>
        <label>Repeat password <input name="confirmPassword" type="password" [(ngModel)]="form.confirmPassword" required autocomplete="new-password" /></label>
      }
      <app-status [action]="action" />
      <button type="submit" [disabled]="action.busy()">{{ mode() === 'login' ? 'Log in' : 'Register' }}</button>
    </form>
  `,
})
export class SignInComponent implements OnInit {
  readonly area = input<Area>();
  readonly username = input('');
  readonly done = output<void>();

  readonly action = new Action();
  protected readonly ruleId = `password-rule-${++nextId}`;
  protected readonly mode = signal<'login' | 'register'>('login');
  private readonly role = computed(() => {
    const area = this.area();
    return area ? AREA_ROLE[area] : null;
  });
  protected readonly canRegister = computed(() => this.role() !== null && this.role() !== 'Admin');
  protected form = { username: '', password: '', confirmPassword: '' };

  private readonly api = inject(ApiFactory).for(null);
  private readonly session = inject(SessionService);
  private destroyed = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => (this.destroyed = true));
  }

  ngOnInit(): void {
    this.form.username = this.username();
  }

  protected switchTo(mode: 'login' | 'register'): void {
    this.mode.set(mode);
    this.action.error.set(null);
  }

  protected async submit(): Promise<void> {
    const { username, password, confirmPassword } = this.form;
    const area = this.area();
    const role = this.role();

    await this.action.run(async () => {
      if (role && this.mode() === 'register') {
        await this.api.register({ username, password, confirmPassword, role });
        this.mode.set('login'); // if only the login fails now, registering again would too
      }
      const login = await this.api.login({ username, password });
      // @BR-platform-ui-019
      if (role && login.role !== role) {
        throw new ApiError(`This area needs an account with the role ${role.toLowerCase()}. ${username} has the role ${login.role.toLowerCase()}.`, 0);
      }
      // @BR-platform-ui-021
      if (this.destroyed) return; // the user has left or chosen another account
      this.session.add(username, login, area);
      this.done.emit();
    });
  }
}
