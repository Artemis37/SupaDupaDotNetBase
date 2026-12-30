import { Component, inject, Injectable, signal } from '@angular/core';

const SHOWN_MS = 6000;

/**
 * Short messages about something that worked. Every area has its own, made anew for each account,
 * so a late answer for the previous account shows nothing.
 */
@Injectable()
export class Toasts {
  private nextId = 1;
  readonly messages = signal<{ id: number; text: string }[]>([]);

  show(text: string): void {
    const id = this.nextId++;
    this.messages.update((all) => [...all, { id, text }]);
    setTimeout(() => this.dismiss(id), SHOWN_MS);
  }

  dismiss(id: number): void {
    this.messages.update((all) => all.filter((m) => m.id !== id));
  }
}

@Component({
  selector: 'app-toasts',
  template: `
    <div class="toasts" role="status">
      @for (m of toasts.messages(); track m.id) {
        <div class="toast">
          <span>{{ m.text }}</span>
          <button type="button" class="btn-icon" aria-label="Dismiss" (click)="toasts.dismiss(m.id)">
            <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4 4l8 8M12 4l-8 8" /></svg>
          </button>
        </div>
      }
    </div>
  `,
})
export class ToastsComponent {
  protected readonly toasts = inject(Toasts);
}
