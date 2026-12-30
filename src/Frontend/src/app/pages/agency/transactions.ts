import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { TransactionType } from '../../core/models';
import { ListComponent } from '../../shared/list';
import { PagedList } from '../../shared/paged-list';

// @BR-platform-ui-009
/** What the agency paid and earned, one line per vehicle. There is nothing to edit or delete. */
@Component({
  selector: 'app-agency-transactions',
  imports: [FormsModule, CurrencyPipe, DatePipe, RouterLink, ListComponent],
  templateUrl: './transactions.html',
})
export class AgencyTransactions {
  private readonly api = inject(ApiService);

  protected readonly transactions = new PagedList(
    (q: { type: TransactionType | null; pageNumber: number; pageSize: number }) => this.api.getTransactions(q),
    { type: null as TransactionType | null },
  );

  constructor() {
    void this.transactions.go(1);
  }
}
