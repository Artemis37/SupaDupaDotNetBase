import { NgTemplateOutlet } from '@angular/common';
import { afterNextRender, Component, computed, DestroyRef, ElementRef, inject, input, OnInit, output, viewChild } from '@angular/core';
import { Action } from './action';
import { returnFocus } from './focus';
import { StatusComponent } from './status';

let nextId = 0;

/**
 * A modal dialog. It is open for as long as it is in the template, so put it in an `@if` and end that on `closed`.
 * With a `submitLabel` its content is a form: `submitted` fires once the fields are valid.
 * While `action` is busy it can't be closed or submitted again. The error of `action` shows above the buttons;
 * one from the last time it was open is cleared.
 */
@Component({
  selector: 'app-dialog',
  imports: [NgTemplateOutlet, StatusComponent],
  template: `
    <ng-template #content><ng-content /></ng-template>
    <dialog #dialog [attr.aria-labelledby]="titleId" (keydown)="onKeydown($event)" (cancel)="onCancel($event)" (close)="onClose()">
      <h2 class="dialog-title" [id]="titleId">{{ title() }}</h2>
      @if (submitLabel(); as label) {
        <form class="dialog-form" (submit)="onSubmit($event)">
          <div class="dialog-body">
            <ng-container [ngTemplateOutlet]="content" />
            @if (action(); as a) { <app-status [action]="a" /> }
          </div>
          <div class="dialog-foot">
            <button #cancel type="button" class="btn-secondary" [disabled]="busy()" (click)="close()">Cancel</button>
            <button type="submit" [class.btn-danger-solid]="danger()" [disabled]="busy()">{{ busy() ? busyLabel() : label }}</button>
          </div>
        </form>
      } @else {
        <div class="dialog-body"><ng-container [ngTemplateOutlet]="content" /></div>
        <div class="dialog-foot">
          <button #cancel type="button" class="btn-secondary" [disabled]="busy()" (click)="close()">Close</button>
        </div>
      }
    </dialog>
  `,
})
export class DialogComponent implements OnInit {
  readonly title = input.required<string>();
  readonly submitLabel = input<string>();
  readonly busyLabel = input('Saving…');
  readonly danger = input(false);
  readonly action = input<Action>();
  readonly submitted = output<void>();
  readonly closed = output<void>();

  protected readonly titleId = `dialog-${++nextId}`;
  protected readonly busy = computed(() => this.action()?.busy() ?? false);

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly cancel = viewChild.required<ElementRef<HTMLButtonElement>>('cancel');
  private destroyed = false;

  constructor() {
    const opener = document.activeElement;
    afterNextRender(() => {
      this.dialog().nativeElement.showModal();
      const field = this.dialog().nativeElement.querySelector<HTMLElement>('.dialog-body :is(input, select, textarea):not(:disabled)');
      (field ?? this.cancel().nativeElement).focus();
    });
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      // After the browser has taken the dialog out of the page.
      setTimeout(() => returnFocus(opener));
    });
  }

  ngOnInit(): void {
    this.action()?.error.set(null);
  }

  close(): void {
    if (!this.busy()) this.closed.emit();
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    if (!this.busy()) this.submitted.emit();
  }

  /** Escape is handled here, because browsers close a dialog on the second Escape even when `cancel` is refused. */
  protected onKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Escape' || event.defaultPrevented) return;
    event.preventDefault();
    this.close();
  }

  /** The back gesture on phones. */
  protected onCancel(event: Event): void {
    if (event.target !== this.dialog().nativeElement) return;
    event.preventDefault();
    this.close();
  }

  /** The browser closed it anyway. */
  protected onClose(): void {
    if (this.destroyed) return;
    if (this.busy()) this.dialog().nativeElement.showModal();
    else this.closed.emit();
  }
}
