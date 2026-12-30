import { Component, input } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

export interface Section {
  /** Relative to the area's address. */
  path: string;
  label: string;
}

/** The sections of an area at the side, and the open one next to them. */
@Component({
  selector: 'app-sections',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <div class="workspace">
      <nav class="side-nav" [attr.aria-label]="label()">
        @for (s of sections(); track s.path) {
          <a [routerLink]="s.path" routerLinkActive="active" ariaCurrentWhenActive="page">{{ s.label }}</a>
        }
      </nav>
      <div class="workspace-main"><router-outlet /></div>
    </div>
  `,
})
export class SectionsComponent {
  readonly sections = input.required<Section[]>();
  readonly label = input('Sections');
}
