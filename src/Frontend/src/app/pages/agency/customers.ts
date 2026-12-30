import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { CustomerDto } from '../../core/models';
import { Action } from '../../shared/action';
import { ConfirmComponent } from '../../shared/confirm';
import { DialogComponent } from '../../shared/dialog';
import { ListComponent } from '../../shared/list';
import { PagedList } from '../../shared/paged-list';
import { SearchComponent } from '../../shared/search';
import { Toasts } from '../../shared/toasts';
import { PHONE_PATTERN } from './phone';

interface CustomerForm {
  /** null for a new one. */
  id: number | null;
  fullName: string;
  email: string;
  phoneNumber: string;
}

@Component({
  selector: 'app-agency-customers',
  imports: [FormsModule, DatePipe, ConfirmComponent, DialogComponent, ListComponent, SearchComponent],
  templateUrl: './customers.html',
})
export class AgencyCustomers {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(Toasts);

  protected readonly customers = new PagedList(
    (q: { searchText: string; pageNumber: number; pageSize: number }) => this.api.getCustomers(q),
    { searchText: '' },
  );

  protected readonly phonePattern = PHONE_PATTERN;
  protected readonly editing = signal<CustomerForm | null>(null);
  protected readonly saving = new Action();
  protected readonly toDelete = signal<CustomerDto | null>(null);
  protected readonly deleting = new Action();

  constructor() {
    void this.customers.go(1);
  }

  protected add(): void {
    this.editing.set({ id: null, fullName: '', email: '', phoneNumber: '' });
  }

  protected edit(c: CustomerDto): void {
    this.editing.set({ id: c.id, fullName: c.fullName, email: c.email ?? '', phoneNumber: c.phoneNumber ?? '' });
  }

  protected async save(form: CustomerForm): Promise<void> {
    const body = { fullName: form.fullName.trim(), email: form.email.trim() || null, phoneNumber: form.phoneNumber.trim() || null };
    await this.saving.run<unknown>(() =>
      form.id === null ? this.api.createCustomer(body) : this.api.updateCustomer(form.id, body),
    );
    if (!this.saving.error()) {
      this.editing.set(null);
      this.toasts.show(form.id === null ? `Customer ${body.fullName} added.` : `Customer ${body.fullName} saved.`);
    }
    void this.customers.reload();
  }

  protected async remove(c: CustomerDto): Promise<void> {
    await this.deleting.run(() => this.api.deleteCustomer(c.id));
    if (!this.deleting.error()) {
      this.toDelete.set(null);
      this.toasts.show(`Customer ${c.fullName} deleted.`);
    }
    void this.customers.reload();
  }
}
