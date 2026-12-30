import { HttpClient, HttpContext, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ConfigService } from './config.service';
import { SKIP_REQUEST_LOG } from './request-log.service';
import {
  AgencyDto,
  ApiResponse,
  BuyRequestDto,
  CatalogItemDto,
  CustomerDto,
  ImportedVehicleStatus,
  ImportResultDto,
  ImportVehiclesRequest,
  HardwareLimitDto,
  InventoryItemDto,
  LoadTestDto,
  LoadTestOverviewDto,
  LoginRequest,
  LoginResponse,
  ManufacturerDto,
  OrderDto,
  PagedResult,
  PaymentDto,
  PaymentMode,
  RegisterRequest,
  RegisterResponse,
  ServiceName,
  SyncRunDto,
  SyncStatusDto,
  TransactionDto,
  TransactionType,
  VehicleDto,
  VehicleModelDto,
  VehicleStatus,
  VehicleType,
} from './models';

/** A failed call, flattened from the ApiResponse error envelope (or a network failure). */
export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly errorCode: string | null = null,
    readonly validationErrors: Record<string, string[]> | null = null,
  ) {
    super(message);
  }

  static from(error: unknown): ApiError {
    if (error instanceof ApiError) return error;
    if (!(error instanceof HttpErrorResponse)) return new ApiError(String(error), 0);

    if (error.status === 0) {
      return new ApiError(`Can't reach ${error.url ?? 'the service'}. Is it running?`, 0);
    }

    const body = error.error as Partial<ApiResponse<unknown>> | null;
    if (body && typeof body === 'object' && 'message' in body) {
      return new ApiError(body.message || error.statusText, error.status, body.errorCode ?? null, body.validationErrors ?? null);
    }

    // ASP.NET's own problem details (e.g. model binding) or an empty 401/403.
    const problem = error.error as { title?: string; errors?: Record<string, string[]> } | null;
    const fallback =
      error.status === 502 || error.status === 504 ? `Can't reach the service behind ${error.url?.split('?')[0] ?? 'this URL'} (the dev proxy got no answer). Is it running?` :
      error.status === 401 ? 'Unauthorized — log in, or your token expired.' :
      error.status === 403 ? 'Forbidden — the active account has the wrong role for this endpoint.' :
      problem?.title ?? error.message;
    return new ApiError(fallback, error.status, null, problem?.errors ?? null);
  }
}

type Params = Record<string, string | number | boolean | null | undefined>;

// A type alias (not an interface) so it stays assignable to Params' index signature.
export type PageQuery = {
  pageNumber?: number;
  pageSize?: number;
};

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(ConfigService);

  // ---------- Identity ----------
  register(body: RegisterRequest) {
    return this.send<RegisterResponse>('POST', 'identity', '/api/auth/register', body);
  }

  login(body: LoginRequest) {
    return this.send<LoginResponse>('POST', 'identity', '/api/auth/login', body);
  }

  // ---------- Manufacturer ----------
  getMyManufacturer() {
    return this.orNull(this.send<ManufacturerDto>('GET', 'manufacturer', '/api/manufacturers/me'));
  }

  createManufacturer(body: { name: string; country?: string | null }) {
    return this.send<unknown>('POST', 'manufacturer', '/api/manufacturers', body);
  }

  getModels() {
    return this.send<VehicleModelDto[]>('GET', 'manufacturer', '/api/models');
  }

  createModel(body: { name: string; type: VehicleType }) {
    return this.send<number>('POST', 'manufacturer', '/api/models', body);
  }

  createVariant(modelId: number, body: { name: string; price: number }) {
    return this.send<number>('POST', 'manufacturer', `/api/models/${modelId}/variants`, body);
  }

  getVehicles(query: PageQuery & { variantId?: number | null; status?: VehicleStatus | null; searchText?: string | null }) {
    return this.send<PagedResult<VehicleDto>>('GET', 'manufacturer', '/api/vehicles', undefined, query);
  }

  createVehicle(body: { variantId: number; vin: string; color: string }) {
    return this.send<number>('POST', 'manufacturer', '/api/vehicles', body);
  }

  updateVehicle(id: number, body: { vin: string; color: string }) {
    return this.send<unknown>('PUT', 'manufacturer', `/api/vehicles/${id}`, body);
  }

  deleteVehicle(id: number) {
    return this.send<unknown>('DELETE', 'manufacturer', `/api/vehicles/${id}`);
  }

  getBuyRequests(query: PageQuery) {
    return this.send<PagedResult<BuyRequestDto>>('GET', 'manufacturer', '/api/buy-requests', undefined, query);
  }

  getCatalog(query: PageQuery & { searchText?: string | null; type?: VehicleType | null }) {
    return this.send<PagedResult<CatalogItemDto>>('GET', 'manufacturer', '/api/catalog', undefined, query);
  }

  // ---------- Agency ----------
  getMyAgency() {
    return this.orNull(this.send<AgencyDto>('GET', 'agency', '/api/agencies/me'));
  }

  createAgency(body: { name: string; address?: string | null }) {
    return this.send<unknown>('POST', 'agency', '/api/agencies', body);
  }

  importVehicles(body: ImportVehiclesRequest) {
    return this.send<ImportResultDto>('POST', 'agency', '/api/imports', body);
  }

  getInventory(query: PageQuery & { status?: ImportedVehicleStatus | null; searchText?: string | null }) {
    return this.send<PagedResult<InventoryItemDto>>('GET', 'agency', '/api/inventory', undefined, query);
  }

  sellVehicle(id: number, body: { customerId: number; salePrice: number }) {
    return this.send<unknown>('POST', 'agency', `/api/inventory/${id}/sell`, body);
  }

  getCustomers(query: PageQuery & { searchText?: string | null }) {
    return this.send<PagedResult<CustomerDto>>('GET', 'agency', '/api/customers', undefined, query);
  }

  createCustomer(body: { fullName: string; email?: string | null; phoneNumber?: string | null }) {
    return this.send<number>('POST', 'agency', '/api/customers', body);
  }

  getTransactions(query: PageQuery & { type?: TransactionType | null }) {
    return this.send<PagedResult<TransactionDto>>('GET', 'agency', '/api/transactions', undefined, query);
  }

  // ---------- Admin: sync job, mock data, payment behaviour ----------
  /** Polled by the Lab page, so it stays out of the request log. */
  getSyncStatus() {
    return this.send<SyncStatusDto>('GET', 'sync', '/api/sync', undefined, undefined, new HttpContext().set(SKIP_REQUEST_LOG, true));
  }

  runSync() {
    return this.send<SyncRunDto>('POST', 'sync', '/api/sync/run', {});
  }

  startSyncJob() {
    return this.send<unknown>('POST', 'sync', '/api/sync/start', {});
  }

  stopSyncJob() {
    return this.send<unknown>('POST', 'sync', '/api/sync/stop', {});
  }

  createMockVehicles(count: number) {
    return this.send<number>('POST', 'manufacturer', '/api/mock-data/vehicles', { count });
  }

  getPaymentMode() {
    return this.send<PaymentMode>('GET', 'payment', '/api/payment-mode');
  }

  setPaymentMode(mode: PaymentMode) {
    return this.send<PaymentMode>('PUT', 'payment', '/api/payment-mode', { mode });
  }

  // ---------- Admin: load tests ----------
  /** Polled by the Lab page, so it stays out of the request log. */
  getLoadTests() {
    return this.send<LoadTestOverviewDto>('GET', 'loadtest', '/api/load-tests', undefined, undefined, new HttpContext().set(SKIP_REQUEST_LOG, true));
  }

  setLoadTestMode(enabled: boolean) {
    return this.send<unknown>('PUT', 'loadtest', '/api/load-test-mode', { enabled });
  }

  setHardwareLimits(limits: HardwareLimitDto[]) {
    return this.send<unknown>('PUT', 'loadtest', '/api/load-test-mode/limits', { limits });
  }

  startLoadTest(body: { targetRate: number; durationMinutes: number }) {
    return this.send<LoadTestDto>('POST', 'loadtest', '/api/load-tests', body);
  }

  stopLoadTest(id: number) {
    return this.send<LoadTestDto>('POST', 'loadtest', `/api/load-tests/${id}/stop`, {});
  }

  // ---------- Sales & Payment ----------
  createOrder(body: { importedVehicleId: number; customerId: number; amount: number }) {
    return this.send<OrderDto>('POST', 'sales', '/api/orders', body);
  }

  /** The 20 latest orders. */
  async getOrders() {
    // @ADR-platform-ui-003
    const page = await this.send<PagedResult<OrderDto>>('GET', 'sales', '/api/orders', undefined, { pageSize: 20 });
    return page.items;
  }

  getPayments() {
    return this.send<PaymentDto[]>('GET', 'payment', '/api/payments');
  }

  // ---------- plumbing ----------

  /** Sends a request and unwraps `data` from the ApiResponse envelope; throws ApiError on failure. */
  private async send<T>(method: string, service: ServiceName, path: string, body?: unknown, query?: Params, context?: HttpContext): Promise<T> {
    try {
      const response = await firstValueFrom(
        this.http.request<ApiResponse<T>>(method, this.config.url(service, path), {
          body: body === undefined ? null : body,
          params: toParams(query),
          context,
        }),
      );
      if (response && response.success === false) {
        throw new ApiError(response.message, 200, response.errorCode, response.validationErrors);
      }
      return assumeUtc(response?.data) as T;
    } catch (error) {
      throw ApiError.from(error);
    }
  }

  /** "GET me" endpoints answer 404 until the profile exists. */
  private async orNull<T>(request: Promise<T>): Promise<T | null> {
    try {
      return await request;
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) return null;
      throw error;
    }
  }
}

// Dates read back from SQL Server come out of the APIs without an offset ("2026-11-27T09:25:25.123"),
// which the browser would read as local time. They're stored as UTC, so mark them as such.
const UNZONED_ISO_DATE = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?$/;

function assumeUtc(value: unknown): unknown {
  if (typeof value === 'string') return UNZONED_ISO_DATE.test(value) ? value + 'Z' : value;
  if (Array.isArray(value)) return value.map(assumeUtc);
  if (value && typeof value === 'object') {
    return Object.fromEntries(Object.entries(value).map(([key, inner]) => [key, assumeUtc(inner)]));
  }
  return value;
}

function toParams(query?: Params): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== null && value !== undefined && value !== '') {
      params = params.set(key, String(value));
    }
  }
  return params;
}
