import { Component, computed, ElementRef, inject, input, signal, viewChild } from '@angular/core';
import { Area, AREA_ROLE, Session } from '../core/accounts';
import { SessionService } from '../core/session.service';
import { DialogComponent } from './dialog';
import { SignInComponent } from './sign-in';

/** Shows the account of an area, and lets the user change, add or forget accounts. */
@Component({
  selector: 'app-account-menu',
  imports: [DialogComponent, SignInComponent],
  host: { '(focusout)': 'onFocusOut($event)', '(keydown.escape)': 'close()', '(document:pointerdown)': 'onPointerDown($event)' },
  template: `
    <button #toggle type="button" class="account-button" [attr.aria-expanded]="open()" (click)="open.set(!open())">
      <svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="5.5" r="2.5" /><path d="M3 13.5c.6-2.6 2.5-4 5-4s4.4 1.4 5 4" /></svg>
      <span class="sr-only">Account:</span>
      <span class="account-name">{{ selected()?.username ?? 'No account' }}</span>
      <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4 6l4 4 4-4" /></svg>
    </button>
    @if (open()) {
      <div class="account-panel">
        <p class="account-panel-title">{{ role() }} accounts</p>
        @if (accounts().length === 0) { <p class="muted small account-panel-title">None yet.</p> }
        <ul>
          @for (s of accounts(); track s.username) {
            <li>
              <button type="button" class="menu-item" [attr.aria-current]="s.username === selected()?.username" (click)="choose(s)">
                <span class="account-name">{{ s.username }}</span>
                @if (session.isExpired(s)) { <span class="muted small">expired</span> }
              </button>
              <button type="button" class="btn-icon" [attr.aria-label]="'Forget ' + s.username" title="Forget this account" (click)="forget(s)">
                <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4 4l8 8M12 4l-8 8" /></svg>
              </button>
            </li>
          }
        </ul>
        <button type="button" class="menu-item menu-item-add" (click)="add()">Add an account</button>
      </div>
    }
    @if (adding()) {
      <app-dialog title="Add an account" [action]="signIn.action" (closed)="adding.set(false)">
        <app-sign-in #signIn [area]="area()" (done)="adding.set(false)" />
      </app-dialog>
    }
  `,
})
export class AccountMenuComponent {
  readonly area = input.required<Area>();

  protected readonly session = inject(SessionService);
  protected readonly open = signal(false);
  protected readonly adding = signal(false);
  protected readonly role = computed(() => AREA_ROLE[this.area()]);
  protected readonly selected = computed(() => this.session.selected(this.area()));
  // @BR-platform-ui-019
  protected readonly accounts = computed(() => this.session.accounts(this.role()));

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly toggle = viewChild.required<ElementRef<HTMLButtonElement>>('toggle');

  protected choose(account: Session): void {
    this.session.select(this.area(), account.username);
    this.close();
  }

  protected forget(account: Session): void {
    this.toggle().nativeElement.focus(); // the pressed button disappears
    this.session.remove(account.username);
  }

  protected add(): void {
    this.close(); // the focus comes back to the toggle when the dialog closes
    this.adding.set(true);
  }

  protected close(): void {
    if (!this.open()) return;
    this.open.set(false);
    this.toggle().nativeElement.focus();
  }

  protected onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (next && !this.host.nativeElement.contains(next)) this.open.set(false);
  }

  protected onPointerDown(event: Event): void {
    if (!this.host.nativeElement.contains(event.target as Node)) this.open.set(false);
  }
}
