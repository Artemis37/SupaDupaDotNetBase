import { DatePipe, JsonPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { RequestLogService } from '../core/request-log.service';

/** Side panel listing every HTTP call with status, timing and the request/response bodies. */
@Component({
  selector: 'app-request-log',
  imports: [DatePipe, JsonPipe],
  template: `
    <div class="log-head">
      <h2>Request log</h2>
      <button type="button" class="btn-small btn-secondary" (click)="log.clear()" [disabled]="log.entries().length === 0">Clear</button>
    </div>
    @if (log.entries().length === 0) {
      <p class="muted small">API calls show up here.</p>
    }
    <ol class="log-list">
      @for (e of log.entries(); track e.id) {
        <li [class.failed]="e.status === 0 || e.status >= 400">
          <button type="button" class="log-line" (click)="toggle(e.id)" [attr.aria-expanded]="open() === e.id">
            <span class="method">{{ e.method }}</span>
            <span class="status">{{ e.status || 'ERR' }}</span>
            <span class="url" [title]="e.url">{{ e.url }}</span>
            <span class="time">{{ e.durationMs }} ms</span>
          </button>
          @if (open() === e.id) {
            <div class="log-detail">
              <div class="muted small">{{ e.time | date: 'mediumTime' }}</div>
              @if (e.requestBody !== null && e.requestBody !== undefined) {
                <h3>Request</h3>
                <pre>{{ e.requestBody | json }}</pre>
              }
              <h3>Response</h3>
              <pre>{{ e.responseBody | json }}</pre>
            </div>
          }
        </li>
      }
    </ol>
  `,
})
export class RequestLogComponent {
  protected readonly log = inject(RequestLogService);
  protected readonly open = signal<number | null>(null);

  toggle(id: number): void {
    this.open.update((current) => (current === id ? null : id));
  }
}
