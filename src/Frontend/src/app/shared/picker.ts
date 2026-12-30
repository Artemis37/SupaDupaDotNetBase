import { Component, DestroyRef, effect, ElementRef, inject, input, model, signal, computed, viewChild } from '@angular/core';
import { ApiError } from '../core/api.service';
import { SEARCH_WAIT_MS } from './search';

export interface PickerOption {
  id: number;
  label: string;
  /** Shown smaller, after the label. */
  hint?: string;
}

/** How many options are shown. A `search` that finds more returns at least one extra, so that the list can say so. */
export const PICKER_SIZE = 50;

let nextId = 0;

/** Chooses one record out of many: type to search, arrow keys and Enter or a click to choose. Browsers add a button to clear it. */
@Component({
  selector: 'app-picker',
  template: `
    <label [attr.for]="id">{{ label() }}</label>
    <input #field [id]="id" type="search" role="combobox" autocomplete="off" spellcheck="false" aria-autocomplete="list"
      [attr.aria-expanded]="open()" [attr.aria-controls]="id + '-list'"
      [attr.aria-activedescendant]="open() && options().length ? id + '-' + active() : null"
      [placeholder]="placeholder()" [required]="required()" [value]="text()"
      (input)="type(field.value)" (click)="show()" (keydown)="onKeydown($event)" (blur)="leave()" />
    <!-- A popover, so that a dialog or table around it can't cut it off. -->
    <div #list popover="manual" class="picker-list" (mousedown)="$event.preventDefault()">
      <div role="status">
        @if (message(); as m) { <div class="picker-message">{{ m }}</div> }
        @if (more()) { <div class="picker-message small">There are more. Type to find them.</div> }
      </div>
      <div role="listbox" [id]="id + '-list'" [attr.aria-label]="label()">
        @for (o of options(); track o.id; let i = $index) {
          <div class="picker-option" role="option" [id]="id + '-' + i" [attr.aria-selected]="i === active()" (click)="choose(o)">
            {{ o.label }} @if (o.hint) { <span class="muted small">{{ o.hint }}</span> }
          </div>
        }
      </div>
    </div>
  `,
})
export class PickerComponent {
  readonly label = input.required<string>();
  readonly placeholder = input('Type to search');
  readonly required = input(false);
  /** Shown when there is nothing to choose from at all. */
  readonly empty = input('No match.');
  /** Gets what the user typed, or an empty text when the list is opened. */
  readonly search = input.required<(text: string) => Promise<PickerOption[]>>();
  readonly selected = model<PickerOption | null>(null);

  protected readonly id = `picker-${++nextId}`;
  protected readonly open = signal(false);
  protected readonly options = signal<PickerOption[]>([]);
  protected readonly more = signal(false);
  protected readonly active = signal(0);
  protected readonly message = signal<string | null>(null);
  /** null when the field shows the choice instead of something typed. */
  private readonly typed = signal<string | null>(null);
  protected readonly text = computed(() => this.typed() ?? this.selected()?.label ?? '');

  private readonly field = viewChild.required<ElementRef<HTMLInputElement>>('field');
  private readonly list = viewChild.required<ElementRef<HTMLElement>>('list');
  private timer?: ReturnType<typeof setTimeout>;
  private latest = 0;

  constructor() {
    effect(() => this.field().nativeElement.setCustomValidity(this.typed() ? 'Choose one from the list.' : ''));
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  protected type(text: string): void {
    this.typed.set(text);
    this.selected.set(null);
    this.searchFor(text, SEARCH_WAIT_MS);
  }

  protected show(): void {
    if (!this.open()) this.searchFor(this.typed() ?? '', 0);
  }

  protected choose(option: PickerOption): void {
    this.typed.set(null);
    this.selected.set(option);
    this.hide();
  }

  protected leave(): void {
    this.typed.set(null);
    this.hide();
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      if (!this.open()) return this.show();
      const count = this.options().length;
      if (count === 0) return;
      this.active.update((i) => (i + (event.key === 'ArrowDown' ? 1 : count - 1)) % count);
      document.getElementById(`${this.id}-${this.active()}`)?.scrollIntoView({ block: 'nearest' });
    } else if (event.key === 'Enter' && this.open()) {
      event.preventDefault();
      const option = this.options()[this.active()];
      if (option) this.choose(option);
    } else if (event.key === 'Escape' && this.open()) {
      event.preventDefault(); // the dialog around it stays open
      this.hide();
    }
  }

  private searchFor(text: string, waitMs: number): void {
    const request = ++this.latest;
    this.options.set([]);
    this.more.set(false);
    this.active.set(0);
    this.message.set('Searching…');
    this.showList();
    clearTimeout(this.timer);
    this.timer = setTimeout(async () => {
      let options: PickerOption[] = [];
      let message: string | null;
      try {
        options = await this.search()(text.trim());
        message = options.length ? null : text.trim() ? 'No match.' : this.empty();
      } catch (error) {
        message = ApiError.from(error).message;
      }
      if (request !== this.latest) return;
      this.options.set(options.slice(0, PICKER_SIZE));
      this.more.set(options.length > PICKER_SIZE);
      this.message.set(message);
    }, waitMs);
  }

  private showList(): void {
    if (this.open()) return;
    this.open.set(true);
    this.list().nativeElement.showPopover();
    this.place();
    document.addEventListener('scroll', this.place, true);
    window.addEventListener('resize', this.place);
  }

  private hide(): void {
    this.stop();
    if (this.open()) this.list().nativeElement.hidePopover();
    this.open.set(false);
  }

  private stop(): void {
    this.latest++;
    clearTimeout(this.timer);
    document.removeEventListener('scroll', this.place, true);
    window.removeEventListener('resize', this.place);
  }

  /** Under the field, or above it when there is more room there. */
  private readonly place = (): void => {
    const field = this.field().nativeElement.getBoundingClientRect();
    const below = window.innerHeight - field.bottom - 12;
    const above = field.top - 12;
    const up = below < 180 && above > below;
    Object.assign(this.list().nativeElement.style, {
      left: `${field.left}px`,
      width: `${field.width}px`,
      top: up ? 'auto' : `${field.bottom + 4}px`,
      bottom: up ? `${window.innerHeight - field.top + 4}px` : 'auto',
      maxHeight: `${Math.min(280, up ? above : below)}px`,
    });
  };
}
