import { DecimalPipe } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { PagedResult } from '../core/models';

@Component({
  selector: 'app-pager',
  imports: [DecimalPipe],
  template: `
    @if (page(); as p) {
      <div class="pager">
        <span>{{ p.totalCount | number }} in total</span>
        <span class="pager-page">Page {{ p.pageNumber | number }} of {{ (p.totalPages || 1) | number }}</span>
        <button type="button" class="btn-small btn-secondary" [disabled]="p.pageNumber <= 1" (click)="pageChange.emit(p.pageNumber - 1)">Previous</button>
        <button type="button" class="btn-small btn-secondary" [disabled]="p.pageNumber >= p.totalPages" (click)="pageChange.emit(p.pageNumber + 1)">Next</button>
      </div>
    }
  `,
})
export class PagerComponent {
  readonly page = input<PagedResult<unknown> | null>(null);
  readonly pageChange = output<number>();
}
