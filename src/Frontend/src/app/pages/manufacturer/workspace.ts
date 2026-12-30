import { Component } from '@angular/core';
import { Section, SectionsComponent } from '../../shared/sections';

/** What a manufacturer sees once logged in: the sections, and the open one. */
@Component({
  selector: 'app-manufacturer-workspace',
  imports: [SectionsComponent],
  template: `<app-sections [sections]="sections" />`,
})
export class ManufacturerWorkspace {
  protected readonly sections: Section[] = [{ path: 'overview', label: 'Overview' }];
}
