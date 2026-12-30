import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { ApiService } from '../../core/api.service';
import { ListComponent } from '../../shared/list';
import { PagedList } from '../../shared/paged-list';

// @BR-platform-ui-009
/** What agencies bought. There is nothing to edit or delete: a buy request stays as it was made. */
@Component({
  selector: 'app-manufacturer-buy-requests',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ListComponent],
  templateUrl: './buy-requests.html',
})
export class ManufacturerBuyRequests {
  private readonly api = inject(ApiService);

  protected readonly buyRequests = new PagedList((q: { pageNumber: number; pageSize: number }) => this.api.getBuyRequests(q), {});
  /** The id of the buy request whose vehicles are shown. */
  protected readonly opened = signal<number | null>(null);

  constructor() {
    void this.buyRequests.go(1);
  }

  protected toggle(id: number): void {
    this.opened.update((opened) => (opened === id ? null : id));
  }
}
