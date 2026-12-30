import { Component, input, output } from '@angular/core';
import { Action } from './action';
import { DialogComponent } from './dialog';

/** Asks before something is deleted. A refusal from the service shows in the dialog, which stays open. */
@Component({
  selector: 'app-confirm',
  imports: [DialogComponent],
  template: `
    <app-dialog [title]="title()" [submitLabel]="confirmLabel()" [busyLabel]="busyLabel()" [danger]="true" [action]="action()"
      (submitted)="confirmed.emit()" (closed)="closed.emit()">
      <ng-content />
    </app-dialog>
  `,
})
export class ConfirmComponent {
  readonly title = input.required<string>();
  readonly confirmLabel = input('Delete');
  readonly busyLabel = input('Deleting…');
  readonly action = input.required<Action>();
  readonly confirmed = output<void>();
  readonly closed = output<void>();
}
