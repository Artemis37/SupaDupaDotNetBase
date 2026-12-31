import { DatePipe } from '@angular/common';
import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiFactory } from '../../core/api.service';
import { AdminAccountDto } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { ConfirmComponent } from '../../shared/confirm';
import { DialogComponent } from '../../shared/dialog';
import { ListComponent } from '../../shared/list';
import { PagedList } from '../../shared/paged-list';
import { Toasts, ToastsComponent } from '../../shared/toasts';
import { LAB_PASSWORD } from './lab-access';

/** An account that can be changed: not the one from the settings. */
type StoredAdmin = AdminAccountDto & { id: number };

interface AdminForm {
  /** null for a new one. */
  id: number | null;
  username: string;
  password: string;
}

/** The admin from the settings, and the admin accounts in the database. Works with the Lab password, because a new system has no admin to log in with. */
@Component({
  selector: 'app-lab-admin-accounts',
  imports: [FormsModule, DatePipe, ConfirmComponent, DialogComponent, ListComponent, ToastsComponent],
  providers: [Toasts],
  templateUrl: './admin-accounts.html',
})
export class LabAdminAccounts {
  private readonly api = inject(ApiFactory).for(null);
  private readonly session = inject(SessionService);
  private readonly toasts = inject(Toasts);

  /** There are only a few, so they all fit on one page. */
  protected readonly accounts = new PagedList(async () => {
    const items = await this.api.getAdminAccounts(LAB_PASSWORD);
    return { items, totalCount: items.length, pageNumber: 1, pageSize: items.length, totalPages: 1 };
  }, {});

  protected readonly editing = signal<AdminForm | null>(null);
  protected readonly saving = new Action();
  protected readonly toDelete = signal<StoredAdmin | null>(null);
  protected readonly deleting = new Action();

  constructor() {
    effect(() => {
      this.session.wipes(); // a wipe deletes them too
      untracked(() => void this.accounts.go(1));
    });
  }

  protected isStored(a: AdminAccountDto): a is StoredAdmin {
    return a.id !== null;
  }

  protected add(): void {
    this.editing.set({ id: null, username: '', password: '' });
  }

  protected edit(a: StoredAdmin): void {
    this.editing.set({ id: a.id, username: a.username, password: '' });
  }

  protected async save(form: AdminForm): Promise<void> {
    const username = form.username.trim().toLowerCase();
    await this.saving.run<unknown>(() =>
      form.id === null
        ? this.api.createAdminAccount(LAB_PASSWORD, { username, password: form.password })
        : this.api.updateAdminAccount(LAB_PASSWORD, form.id, { username, password: form.password || null }),
    );
    if (!this.saving.error()) {
      this.editing.set(null);
      this.toasts.show(form.id === null ? `Admin ${username} added. You can log in with it now.` : `Admin ${username} saved.`);
    }
    void this.accounts.reload();
  }

  protected async remove(a: StoredAdmin): Promise<void> {
    await this.deleting.run(() => this.api.deleteAdminAccount(LAB_PASSWORD, a.id));
    if (!this.deleting.error()) {
      this.toDelete.set(null);
      this.session.remove(a.username);
      this.toasts.show(`Admin ${a.username} deleted.`);
    }
    void this.accounts.reload();
  }
}
