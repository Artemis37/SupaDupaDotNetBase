import { Component } from '@angular/core';
import { Section, SectionsComponent } from '../../shared/sections';

/** What an agency sees once logged in: the sections, and the open one. */
@Component({
  selector: 'app-agency-workspace',
  imports: [SectionsComponent],
  template: `<app-sections [sections]="sections" />`,
})
export class AgencyWorkspace {
  protected readonly sections: Section[] = [{ path: 'overview', label: 'Overview' }];
}
