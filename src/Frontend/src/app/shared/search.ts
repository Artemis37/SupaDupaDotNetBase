import { Component, DestroyRef, inject, input, output } from '@angular/core';

export const SEARCH_WAIT_MS = 300;

/** A search field that waits until the user stops typing. */
@Component({
  selector: 'app-search',
  template: `
    <label>{{ label() }}
      <input #field type="search" autocomplete="off" [placeholder]="placeholder()" (input)="type(field.value)" />
    </label>
  `,
})
export class SearchComponent {
  readonly label = input('Search');
  readonly placeholder = input('');
  readonly search = output<string>();

  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  protected type(text: string): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.search.emit(text.trim()), SEARCH_WAIT_MS);
  }
}
