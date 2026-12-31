import { HttpClient, HttpContext, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { inject, Injectable, Provider } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Area } from './accounts';
import { ConfigService } from './config.service';
import { SKIP_REQUEST_LOG } from './request-log.service';
import { SessionService } from './session.service';
import {
  AdminAccountDto,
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
  MarketSalesDto,
  MarketStockDto,
  OrderDto,
  OrderStatus,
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
  WipedService,
} from './models';

const SERVICE_LABEL: Record<ServiceName, string> = {
  identity: 'Identity',
  manufacturer: 'Manufacturer',
  agency: 'Agency',
  sync: 'Sync',
  sales: 'Sales',
  payment: 'Payment',
  loadtest: 'LoadTest',
};

const UNREACHABLE = [0, 502, 504];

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

  /** Nothing answered. 502 and 504 come from the dev server's proxy when nothing answers behind it. */
  get unreachable(): boolean {
    return UNREACHABLE.includes(this.status);
  }

  static from(error: unknown, service?: ServiceName): ApiError {
    if (error instanceof ApiError) return error;
    if (!(error instanceof HttpErrorResponse)) return new ApiError(error instanceof Error ? error.message : String(error), 0);

    if (UNREACHABLE.includes(error.status)) {
      return new ApiError(`The ${service ? SERVICE_LABEL[service] + ' ' : ''}service can't be reached right now. Try again in a moment.`, error.status);
    }

    const body = error.error as Partial<ApiResponse<unknown>> | null;
    if (body && typeof body === 'object' && 'message' in body) {
      return new ApiError(body.message || error.statusText, error.status, body.errorCode ?? null, body.validationErrors ?? null);
    }

    // ASP.NET's own problem details (e.g. model binding) or an empty 401/403.
    const problem = error.error as { title?: string; errors?: Record<string, string[]> } | null;
    const fallback =
      error.status === 401 ? 'This login is no longer accepted. Log in again.' :
      error.status === 403 ? "This account isn't allowed to do that." :
      problem?.title ?? error.message;
    return new ApiError(fallback, error.status, null, problem?.errors ?? null);
  }
}

/** The services that know what their companies sold and have in stock. */
export type MarketSide = Extract<ServiceName, 'agency' | 'manufacturer'>;

type Params = Record<string, string | number | boolean | number[] | null | undefined>;

// A type alias (not an interface) so it stays assignable to Params' index signature.
export type PageQuery = {
  pageNumber?: number;
  pageSize?: number;
};

// @ADR-platform-ui-001
/** The API client of one account. It sends the token it was made with for as long as it lives. */
export class ApiService {
  constructor(
    private readonly http: HttpClient,
    private readonly config: ConfigService,
    private readonly session: SessionService,
    private readonly token: string | null,
  ) {}

  // ---------- Identity ----------
  register(body: RegisterRequest) {
    return this.send<RegisterResponse>('POST', 'identity', '/api/auth/register', body);
  }

  login(body: LoginRequest) {
    return this.send<LoginResponse>('POST', 'identity', '/api/auth/login', body);
  }

  /** The admin accounts need the password of the Lab instead of a login. */
  getAdminAccounts(labPassword: string) {
    return this.send<AdminAccountDto[]>('GET', 'identity', '/api/admin-accounts', undefined, undefined, undefined, labHeader(labPassword));
  }

  createAdminAccount(labPassword: string, body: { username: string; password: string }) {
    return this.send<number>('POST', 'identity', '/api/admin-accounts', body, undefined, undefined, labHeader(labPassword));
  }

  /** Without a password, the account keeps the one it has. */
  updateAdminAccount(labPassword: string, id: number, body: { username: string; password: string | null }) {
    return this.send<unknown>('PUT', 'identity', `/api/admin-accounts/${id}`, body, undefined, undefined, labHeader(labPassword));
  }

  deleteAdminAccount(labPassword: string, id: number) {
    return this.send<unknown>('DELETE', 'identity', `/api/admin-accounts/${id}`, undefined, undefined, undefined, labHeader(labPassword));
  }

  // ---------- Manufacturer ----------
  getMyManufacturer() {
    return this.orNull(this.send<ManufacturerDto>('GET', 'manufacturer', '/api/manufacturers/me'));
  }

  createManufacturer(body: { name: string; country?: string | null }) {
    return this.send<unknown>('POST', 'manufacturer', '/api/manufacturers', body);
  }

  updateManufacturer(body: { name: string; country?: string | null }) {
    return this.send<unknown>('PUT', 'manufacturer', '/api/manufacturers/me', body);
  }

  getModels() {
    return this.send<VehicleModelDto[]>('GET', 'manufacturer', '/api/models');
  }

  createModel(body: { name: string; type: VehicleType }) {
    return this.send<number>('POST', 'manufacturer', '/api/models', body);
  }

  updateModel(id: number, body: { name: string; type: VehicleType }) {
    return this.send<unknown>('PUT', 'manufacturer', `/api/models/${id}`, body);
  }

  deleteModel(id: number) {
    return this.send<unknown>('DELETE', 'manufacturer', `/api/models/${id}`);
  }

  createVariant(modelId: number, body: { name: string; price: number }) {
    return this.send<number>('POST', 'manufacturer', `/api/models/${modelId}/variants`, body);
  }

  updateVariant(modelId: number, id: number, body: { name: string; price: number }) {
    return this.send<unknown>('PUT', 'manufacturer', `/api/models/${modelId}/variants/${id}`, body);
  }

  deleteVariant(modelId: number, id: number) {
    return this.send<unknown>('DELETE', 'manufacturer', `/api/models/${modelId}/variants/${id}`);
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

  updateAgency(body: { name: string; address?: string | null }) {
    return this.send<unknown>('PUT', 'agency', '/api/agencies/me', body);
  }

  importVehicles(body: ImportVehiclesRequest) {
    return this.send<ImportResultDto>('POST', 'agency', '/api/imports', body);
  }

  /** At most 100 `ids`. */
  getInventory(query: PageQuery & { status?: ImportedVehicleStatus | null; searchText?: string | null; ids?: number[] }) {
    return this.send<PagedResult<InventoryItemDto>>('GET', 'agency', '/api/inventory', undefined, query);
  }

  /** At most 100 `ids`. */
  getCustomers(query: PageQuery & { searchText?: string | null; ids?: number[] }) {
    return this.send<PagedResult<CustomerDto>>('GET', 'agency', '/api/customers', undefined, query);
  }

  createCustomer(body: { fullName: string; email?: string | null; phoneNumber?: string | null }) {
    return this.send<number>('POST', 'agency', '/api/customers', body);
  }

  updateCustomer(id: number, body: { fullName: string; email?: string | null; phoneNumber?: string | null }) {
    return this.send<unknown>('PUT', 'agency', `/api/customers/${id}`, body);
  }

  deleteCustomer(id: number) {
    return this.send<unknown>('DELETE', 'agency', `/api/customers/${id}`);
  }

  getTransactions(query: PageQuery & { type?: TransactionType | null }) {
    return this.send<PagedResult<TransactionDto>>('GET', 'agency', '/api/transactions', undefined, query);
  }

  // ---------- Admin: sync job, mock data, payment behaviour ----------
  /** Polled by the Lab, so it stays out of the request log. */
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

  // @ADR-main-control-001
  /** Deletes all data of one service. */
  wipe(service: WipedService, password: string) {
    return this.send<unknown>('POST', service, '/api/wipe', { password });
  }

  // ---------- Admin: load tests ----------
  /** Polled by the Lab, so it stays out of the request log. */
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

  // @ADR-platform-ui-003
  /** Newest first. */
  getOrders(query: PageQuery & { status?: OrderStatus | null }) {
    return this.send<PagedResult<OrderDto>>('GET', 'sales', '/api/orders', undefined, query);
  }

  getPayments() {
    return this.send<PaymentDto[]>('GET', 'payment', '/api/payments');
  }

  // ---------- Figures about all companies ----------
  /** Without a month it is the whole year, and without a year all time. */
  getMarketSales(side: MarketSide, period: { year: number | null; month: number | null }) {
    return this.send<MarketSalesDto>('GET', side, '/api/market/sales', undefined, period);
  }

  getMarketStock(side: MarketSide) {
    return this.send<MarketStockDto[]>('GET', side, '/api/market/stock');
  }

  // ---------- plumbing ----------

  /** Sends a request and unwraps `data` from the ApiResponse envelope; throws ApiError on failure. */
  private async send<T>(method: string, service: ServiceName, path: string, body?: unknown, query?: Params, context?: HttpContext, headers?: Record<string, string>): Promise<T> {
    try {
      const response = await firstValueFrom(
        this.http.request<ApiResponse<T>>(method, this.config.url(service, path), {
          body: body === undefined ? null : body,
          params: toParams(query),
          headers: { ...headers, ...(this.token ? { Authorization: `Bearer ${this.token}` } : {}) },
          context,
        }),
      );
      if (response && response.success === false) {
        throw new ApiError(response.message, 200, response.errorCode, response.validationErrors);
      }
      return assumeUtc(response?.data) as T;
    } catch (error) {
      // @BR-platform-ui-020
      if (this.token && error instanceof HttpErrorResponse && error.status === 401) this.session.refuse(this.token);
      throw ApiError.from(error, service);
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

@Injectable({ providedIn: 'root' })
export class ApiFactory {
  private readonly http = inject(HttpClient);
  private readonly config = inject(ConfigService);
  private readonly session = inject(SessionService);

  /** Without a token it can only register and log in. */
  for(token: string | null): ApiService {
    return new ApiService(this.http, this.config, this.session, token);
  }
}

// @ADR-platform-ui-001
/** An ApiService for the account the area uses at the moment it is created. */
export function provideApi(area: Area): Provider {
  return {
    provide: ApiService,
    useFactory: () => inject(ApiFactory).for(inject(SessionService).selected(area)?.token ?? null),
  };
}

// @ADR-dashboard-006
/** An ApiService for whichever account has a valid login at the moment it is created. */
export function provideApiOfAnyAccount(): Provider {
  return {
    provide: ApiService,
    useFactory: () => inject(ApiFactory).for(inject(SessionService).anyValid()?.token ?? null),
  };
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

function labHeader(password: string): Record<string, string> {
  return { 'X-Lab-Password': password };
}

function toParams(query?: Params): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (Array.isArray(value)) {
      for (const item of value) params = params.append(key, item);
    } else if (value !== null && value !== undefined && value !== '') {
      params = params.set(key, String(value));
    }
  }
  return params;
}
