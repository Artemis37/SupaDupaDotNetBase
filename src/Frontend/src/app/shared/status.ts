import { Component, input } from '@angular/core';
import { KeyValuePipe } from '@angular/common';
import { Action } from './action';

/** Shows an Action's outcome: the error message (with validation errors), or the success message. */
@Component({
  selector: 'app-status',
  imports: [KeyValuePipe],
  template: `
    @if (action().error(); as error) {
      <div class="alert alert-error" role="alert">
        <strong>{{ error.status ? error.status + ' ' : '' }}{{ error.errorCode ?? 'Error' }}</strong>: {{ error.message }}
        @if (error.validationErrors) {
          <ul>
            @for (entry of error.validationErrors | keyvalue; track entry.key) {
              @for (message of entry.value; track $index) {
                <li><code>{{ entry.key }}</code> {{ message }}</li>
              }
            }
          </ul>
        }
      </div>
    } @else if (action().success(); as message) {
      <div class="alert alert-ok" role="status">{{ message }}</div>
    }
  `,
})
export class StatusComponent {
  readonly action = input.required<Action>();
}
