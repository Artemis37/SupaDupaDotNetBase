import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import {
  AgencyDto,
  CatalogItemDto,
  CustomerDto,
  ImportedVehicleStatus,
  ImportResultDto,
  InventoryItemDto,
  PagedResult,
  TransactionDto,
  TransactionType,
  VehicleType,
} from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { PagerComponent } from '../../shared/pager';
import { RoleGuardComponent } from '../../shared/role-guard';
import { StatusComponent } from '../../shared/status';

@Component({
  selector: 'app-agency-page',
  imports: [FormsModule, DatePipe, CurrencyPipe, StatusComponent, PagerComponent, RoleGuardComponent],
  templateUrl: './agency.html',
})
export class AgencyPage {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionService);

  protected readonly vehicleTypes: VehicleType[] = ['Car', 'Motorcycle'];
  protected readonly inventoryStatuses: ImportedVehicleStatus[] = ['InStock', 'Reserved', 'Sold'];
  protected readonly transactionTypes: TransactionType[] = ['Import', 'Sale'];

  // Profile
  protected readonly profile = signal<AgencyDto | null | undefined>(undefined);
  protected readonly profileAction = new Action();
  protected profileForm = { name: '', address: '' };

  // Catalog (Manufacturer service) + import
  protected readonly catalog = signal<PagedResult<CatalogItemDto> | null>(null);
  protected readonly catalogAction = new Action();
  protected catalogFilter: { searchText: string; type: VehicleType | null; pageNumber: number } = { searchText: '', type: null, pageNumber: 1 };
  protected quantities: Record<number, number> = {};
  protected readonly importAction = new Action();
  protected readonly lastImport = signal<ImportResultDto | null>(null);
  protected vehicleIdsText = '';

  // Inventory + sale
  protected readonly inventory = signal<PagedResult<InventoryItemDto> | null>(null);
  protected readonly inventoryAction = new Action();
  protected inventoryFilter: { status: ImportedVehicleStatus | null; searchText: string; pageNumber: number } = { status: null, searchText: '', pageNumber: 1 };
  protected readonly sellingId = signal<number | null>(null);
  protected sellForm: { customerId: number | null; salePrice: number | null } = { customerId: null, salePrice: null };

  // Customers
  protected readonly customers = signal<PagedResult<CustomerDto> | null>(null);
  protected readonly allCustomers = signal<CustomerDto[]>([]);
  protected readonly customersAction = new Action();
  protected customerFilter = { searchText: '', pageNumber: 1 };
  protected customerForm = { fullName: '', email: '', phoneNumber: '' };

  // Transactions
  protected readonly transactions = signal<PagedResult<TransactionDto> | null>(null);
  protected readonly transactionsAction = new Action();
  protected transactionFilter: { type: TransactionType | null; pageNumber: number } = { type: null, pageNumber: 1 };

  constructor() {
    // Reload whenever a different agency account becomes active.
    effect(() => {
      const active = this.session.active();
      if (active?.role === 'Agency') {
        untracked(() => this.reloadAll());
      }
    });
  }

  reloadAll(): void {
    this.lastImport.set(null);
    void this.loadProfile();
    void this.loadCatalog();
    void this.loadInventory();
    void this.loadCustomers();
    void this.loadTransactions();
  }

  // ---------- profile ----------
  async loadProfile(): Promise<void> {
    this.profile.set(undefined);
    const result = await this.profileAction.run(() => this.api.getMyAgency());
    this.profile.set(result ?? null);
  }

  async createProfile(): Promise<void> {
    const ok = await this.profileAction.run(
      () => this.api.createAgency({ name: this.profileForm.name, address: this.profileForm.address || null }),
      'Profile created.',
    );
    if (ok !== undefined) this.profile.set(await this.api.getMyAgency());
  }

  // ---------- catalog & import ----------
  async loadCatalog(pageNumber = this.catalogFilter.pageNumber): Promise<void> {
    this.catalogFilter.pageNumber = pageNumber;
    const page = await this.catalogAction.run(() =>
      this.api.getCatalog({ searchText: this.catalogFilter.searchText, type: this.catalogFilter.type, pageNumber, pageSize: 10 }),
    );
    if (page) this.catalog.set(page);
  }

  async importVariant(item: CatalogItemDto): Promise<void> {
    const quantity = this.quantities[item.variantId] ?? 1;
    await this.runImport(() => this.api.importVehicles({ variantId: item.variantId, quantity }));
  }

  async importVehicleIds(): Promise<void> {
    const vehicleIds = this.vehicleIdsText
      .split(/[\s,;]+/)
      .filter(Boolean)
      .map(Number)
      .filter((n) => Number.isInteger(n) && n > 0);
    await this.runImport(() => this.api.importVehicles({ vehicleIds }));
  }

  private async runImport(call: () => Promise<ImportResultDto>): Promise<void> {
    const result = await this.importAction.run(call, (r) =>
      `Imported ${r.vehicles.length} vehicle(s) from ${r.manufacturerName} for ${r.totalAmount.toLocaleString(undefined, { style: 'currency', currency: 'USD' })} (buy request #${r.buyRequestId}).`,
    );
    if (result) {
      this.lastImport.set(result);
      this.vehicleIdsText = '';
      void this.loadCatalog();
      void this.loadInventory();
      void this.loadTransactions();
    }
  }

  // ---------- inventory & sale ----------
  async loadInventory(pageNumber = this.inventoryFilter.pageNumber): Promise<void> {
    this.inventoryFilter.pageNumber = pageNumber;
    const page = await this.inventoryAction.run(() =>
      this.api.getInventory({ status: this.inventoryFilter.status, searchText: this.inventoryFilter.searchText, pageNumber, pageSize: 10 }),
    );
    if (page) this.inventory.set(page);
  }

  startSell(item: InventoryItemDto): void {
    this.sellForm = { customerId: this.allCustomers()[0]?.id ?? null, salePrice: item.purchasePrice };
    this.sellingId.set(item.id);
  }

  async sell(): Promise<void> {
    const id = this.sellingId();
    const { customerId, salePrice } = this.sellForm;
    if (id === null || customerId === null) return;
    const ok = await this.inventoryAction.run(
      () => this.api.sellVehicle(id, { customerId, salePrice: salePrice ?? 0 }),
      `Vehicle #${id} sold.`,
    );
    if (ok !== undefined) {
      this.sellingId.set(null);
      const message = this.inventoryAction.success();
      await this.loadInventory();
      this.inventoryAction.success.set(message);
      void this.loadTransactions();
    }
  }

  // ---------- customers ----------
  async loadCustomers(pageNumber = this.customerFilter.pageNumber): Promise<void> {
    this.customerFilter.pageNumber = pageNumber;
    const page = await this.customersAction.run(() =>
      this.api.getCustomers({ searchText: this.customerFilter.searchText, pageNumber, pageSize: 10 }),
    );
    if (page) this.customers.set(page);
    // The sell form picks from every customer (the API caps a page at 100).
    const all = await this.api.getCustomers({ pageNumber: 1, pageSize: 100 }).catch(() => null);
    if (all) this.allCustomers.set(all.items);
  }

  async createCustomer(): Promise<void> {
    const { fullName, email, phoneNumber } = this.customerForm;
    const id = await this.customersAction.run(
      () => this.api.createCustomer({ fullName, email: email || null, phoneNumber: phoneNumber || null }),
      (id) => `Customer #${id} created.`,
    );
    if (id !== undefined) {
      this.customerForm = { fullName: '', email: '', phoneNumber: '' };
      const message = this.customersAction.success();
      await this.loadCustomers();
      this.customersAction.success.set(message);
    }
  }

  // ---------- transactions ----------
  async loadTransactions(pageNumber = this.transactionFilter.pageNumber): Promise<void> {
    this.transactionFilter.pageNumber = pageNumber;
    const page = await this.transactionsAction.run(() =>
      this.api.getTransactions({ type: this.transactionFilter.type, pageNumber, pageSize: 10 }),
    );
    if (page) this.transactions.set(page);
  }
}
