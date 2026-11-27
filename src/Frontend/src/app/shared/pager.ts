import { Component, input, output } from '@angular/core';
import { PagedResult } from '../core/models';

@Component({
  selector: 'app-pager',
  template: `
    @if (page(); as p) {
      <div class="pager">
        <button type="button" class="btn-small" [disabled]="p.pageNumber <= 1" (click)="pageChange.emit(p.pageNumber - 1)">‹ Prev</button>
        <span>Page {{ p.pageNumber }} of {{ p.totalPages || 1 }} · {{ p.totalCount }} total</span>
        <button type="button" class="btn-small" [disabled]="p.pageNumber >= p.totalPages" (click)="pageChange.emit(p.pageNumber + 1)">Next ›</button>
      </div>
    }
  `,
})
export class PagerComponent {
  readonly page = input<PagedResult<unknown> | null>(null);
  readonly pageChange = output<number>();
}
