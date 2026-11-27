import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { BuyRequestDto, ManufacturerDto, PagedResult, VehicleDto, VehicleModelDto, VehicleStatus, VehicleType } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { Action } from '../../shared/action';
import { PagerComponent } from '../../shared/pager';
import { RoleGuardComponent } from '../../shared/role-guard';
import { StatusComponent } from '../../shared/status';
import { randomVin } from '../../shared/vin';

@Component({
  selector: 'app-manufacturer-page',
  imports: [FormsModule, DatePipe, CurrencyPipe, StatusComponent, PagerComponent, RoleGuardComponent],
  templateUrl: './manufacturer.html',
})
export class ManufacturerPage {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionService);

  protected readonly vehicleTypes: VehicleType[] = ['Car', 'Motorcycle'];
  protected readonly vehicleStatuses: VehicleStatus[] = ['Available', 'Sold'];

  // Profile
  protected readonly profile = signal<ManufacturerDto | null | undefined>(undefined);
  protected readonly profileAction = new Action();
  protected profileForm = { name: '', country: '' };

  // Models & variants
  protected readonly models = signal<VehicleModelDto[]>([]);
  protected readonly variants = computed(() =>
    this.models().flatMap((m) => m.variants.map((v) => ({ ...v, label: `${m.name} · ${v.name}` }))),
  );
  protected readonly modelsAction = new Action();
  protected modelForm: { name: string; type: VehicleType } = { name: '', type: 'Car' };
  protected variantForm: { modelId: number | null; name: string; price: number | null } = { modelId: null, name: '', price: null };

  // Vehicles
  protected readonly vehicles = signal<PagedResult<VehicleDto> | null>(null);
  protected readonly vehiclesAction = new Action();
  protected vehicleFilter: { variantId: number | null; status: VehicleStatus | null; searchText: string; pageNumber: number } =
    { variantId: null, status: null, searchText: '', pageNumber: 1 };
  protected vehicleForm: { variantId: number | null; vin: string; color: string } = { variantId: null, vin: randomVin(), color: '' };
  protected readonly editingId = signal<number | null>(null);
  protected editForm = { vin: '', color: '' };

  // Buy requests
  protected readonly buyRequests = signal<PagedResult<BuyRequestDto> | null>(null);
  protected readonly buyRequestsAction = new Action();
  protected buyRequestPage = 1;
  protected readonly expandedRequest = signal<number | null>(null);

  constructor() {
    // Reload whenever a different manufacturer account becomes active.
    effect(() => {
      const active = this.session.active();
      if (active?.role === 'Manufacturer') {
        untracked(() => this.reloadAll());
      }
    });
  }

  reloadAll(): void {
    void this.loadProfile();
    void this.loadModels();
    void this.loadVehicles();
    void this.loadBuyRequests();
  }

  async loadProfile(): Promise<void> {
    this.profile.set(undefined);
    const result = await this.profileAction.run(() => this.api.getMyManufacturer());
    this.profile.set(result ?? null);
  }

  async createProfile(): Promise<void> {
    const ok = await this.profileAction.run(
      () => this.api.createManufacturer({ name: this.profileForm.name, country: this.profileForm.country || null }),
      'Profile created.',
    );
    if (ok !== undefined) {
      this.profile.set(await this.api.getMyManufacturer());
    }
  }

  async loadModels(): Promise<void> {
    const models = await this.modelsAction.run(() => this.api.getModels());
    if (models) this.models.set(models);
  }

  async createModel(): Promise<void> {
    const id = await this.modelsAction.run(() => this.api.createModel(this.modelForm), (id) => `Model #${id} created.`);
    if (id !== undefined) {
      this.modelForm = { name: '', type: this.modelForm.type };
      this.variantForm.modelId = id;
      await this.reloadModelsKeepingMessage();
    }
  }

  async createVariant(): Promise<void> {
    const { modelId, name, price } = this.variantForm;
    if (modelId === null) return; // the button is disabled until a model is picked
    const id = await this.modelsAction.run(
      () => this.api.createVariant(modelId, { name, price: price ?? 0 }),
      (id) => `Variant #${id} created.`,
    );
    if (id !== undefined) {
      this.variantForm = { modelId, name: '', price: null };
      this.vehicleForm.variantId = id;
      await this.reloadModelsKeepingMessage();
    }
  }

  async loadVehicles(pageNumber = this.vehicleFilter.pageNumber): Promise<void> {
    this.vehicleFilter.pageNumber = pageNumber;
    const page = await this.vehiclesAction.run(() =>
      this.api.getVehicles({
        variantId: this.vehicleFilter.variantId,
        status: this.vehicleFilter.status,
        searchText: this.vehicleFilter.searchText,
        pageNumber,
        pageSize: 10,
      }),
    );
    if (page) this.vehicles.set(page);
  }

  async createVehicle(): Promise<void> {
    const { variantId, vin, color } = this.vehicleForm;
    const id = await this.vehiclesAction.run(
      () => this.api.createVehicle({ variantId: variantId ?? 0, vin, color }),
      (id) => `Vehicle #${id} created.`,
    );
    if (id !== undefined) {
      this.vehicleForm = { variantId, vin: randomVin(), color: '' };
      await this.refreshAfterVehicleChange();
    }
  }

  newVin(): void {
    this.vehicleForm.vin = randomVin();
  }

  startEdit(vehicle: VehicleDto): void {
    this.editForm = { vin: vehicle.vin, color: vehicle.color };
    this.editingId.set(vehicle.id);
  }

  async saveEdit(): Promise<void> {
    const id = this.editingId();
    if (id === null) return;
    const ok = await this.vehiclesAction.run(() => this.api.updateVehicle(id, this.editForm), `Vehicle #${id} updated.`);
    if (ok !== undefined) {
      this.editingId.set(null);
      await this.refreshAfterVehicleChange();
    }
  }

  async deleteVehicle(vehicle: VehicleDto): Promise<void> {
    if (!confirm(`Delete vehicle #${vehicle.id} (${vehicle.vin})?`)) return;
    const ok = await this.vehiclesAction.run(() => this.api.deleteVehicle(vehicle.id), `Vehicle #${vehicle.id} deleted.`);
    if (ok !== undefined) await this.refreshAfterVehicleChange();
  }

  async loadBuyRequests(pageNumber = this.buyRequestPage): Promise<void> {
    this.buyRequestPage = pageNumber;
    const page = await this.buyRequestsAction.run(() => this.api.getBuyRequests({ pageNumber, pageSize: 10 }));
    if (page) this.buyRequests.set(page);
  }

  toggleRequest(id: number): void {
    this.expandedRequest.update((current) => (current === id ? null : id));
  }

  /** Reloads the vehicle list and the models (for available counts) without wiping the last success message. */
  private async refreshAfterVehicleChange(): Promise<void> {
    const message = this.vehiclesAction.success();
    await this.loadVehicles();
    this.vehiclesAction.success.set(message);
    await this.loadModels();
  }

  private async reloadModelsKeepingMessage(): Promise<void> {
    const message = this.modelsAction.success();
    await this.loadModels();
    this.modelsAction.success.set(message);
  }
}
