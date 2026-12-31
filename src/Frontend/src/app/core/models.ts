// Shapes of the SupaDupa APIs. Enums are serialized as strings (JsonStringEnumConverter).

export type ServiceName = 'identity' | 'manufacturer' | 'agency' | 'sync' | 'sales' | 'payment' | 'loadtest';
/** LoadTest has no database. */
export type WipedService = Exclude<ServiceName, 'loadtest'>;

export type AccountRole = 'Manufacturer' | 'Agency' | 'Admin';
export type VehicleType = 'Motorcycle' | 'Car';
export type VehicleStatus = 'Available' | 'Sold';
export type BuyRequestStatus = 'Pending' | 'Accepted' | 'Rejected';
export type ImportedVehicleStatus = 'InStock' | 'Reserved' | 'Sold';
export type TransactionType = 'Import' | 'Sale';

export interface ApiResponse<T> {
  success: boolean;
  message: string;
  data: T | null;
  errorCode: string | null;
  timestamp: string;
  validationErrors: Record<string, string[]> | null;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
}

// ---- Identity ----
export interface RegisterRequest {
  username: string;
  password: string;
  confirmPassword: string;
  role: AccountRole;
}

export interface RegisterResponse {
  accountId: number;
  tenantId: string;
  username: string;
  role: AccountRole;
}

export interface AdminAccountDto {
  /** null for the admin from the settings, which can't be changed or deleted. */
  id: number | null;
  username: string;
  createdAt: string | null;
}

export interface LoginRequest {
  username: string;
  password: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  tenantId: string;
  role: AccountRole;
}

// ---- Manufacturer ----
export interface ManufacturerDto {
  id: string;
  name: string;
  country: string | null;
  createdAt: string | null;
}

export interface VehicleVariantDto {
  id: number;
  modelId: number;
  name: string;
  price: number;
  availableCount: number;
}

export interface VehicleModelDto {
  id: number;
  name: string;
  type: VehicleType;
  variants: VehicleVariantDto[];
}

export interface VehicleDto {
  id: number;
  variantId: number;
  variantName: string;
  modelId: number;
  modelName: string;
  type: VehicleType;
  vin: string;
  color: string;
  status: VehicleStatus;
  soldToAgencyId: string | null;
  soldAt: string | null;
  createdAt: string | null;
}

export interface CatalogItemDto {
  manufacturerId: string;
  manufacturerName: string;
  modelId: number;
  modelName: string;
  type: VehicleType;
  variantId: number;
  variantName: string;
  price: number;
  availableCount: number;
}

export interface BuyRequestVehicleDto {
  vehicleId: number;
  vin: string;
  color: string;
  unitPrice: number;
  variantId: number;
  variantName: string;
  modelId: number;
  modelName: string;
  type: VehicleType;
}

export interface BuyRequestDto {
  id: number;
  manufacturerId: string;
  manufacturerName: string;
  agencyId: string;
  status: BuyRequestStatus;
  totalAmount: number;
  requestedAt: string;
  vehicles: BuyRequestVehicleDto[];
}

// ---- Agency ----
export interface AgencyDto {
  id: string;
  name: string;
  address: string | null;
  createdAt: string | null;
}

export interface InventoryItemDto {
  id: number;
  vehicleId: number;
  vin: string;
  color: string;
  manufacturerId: string;
  manufacturerName: string;
  modelId: number;
  modelName: string;
  type: VehicleType;
  variantId: number;
  variantName: string;
  buyRequestId: number;
  purchasePrice: number;
  salePrice: number | null;
  status: ImportedVehicleStatus;
  importedAt: string;
  soldAt: string | null;
  customerId: number | null;
}

export interface ImportResultDto {
  buyRequestId: number;
  manufacturerId: string;
  manufacturerName: string;
  totalAmount: number;
  vehicles: InventoryItemDto[];
}

export interface ImportVehiclesRequest {
  variantId?: number;
  quantity?: number;
  vehicleIds?: number[];
}

export interface CustomerDto {
  id: number;
  fullName: string;
  email: string | null;
  phoneNumber: string | null;
  createdAt: string | null;
}

export interface TransactionDto {
  id: number;
  type: TransactionType;
  amount: number;
  occurredAt: string;
  importedVehicleId: number;
  vin: string;
  buyRequestId: number | null;
  customerId: number | null;
  customerName: string | null;
}

// ---- Sync ----
export type SyncTrigger = 'Manual' | 'Schedule';
export type SyncRunStatus = 'Running' | 'Succeeded' | 'Failed' | 'Stopped';

export interface SyncRunDto {
  id: number;
  trigger: SyncTrigger;
  status: SyncRunStatus;
  startedAt: string;
  finishedAt: string | null;
  vehiclesRead: number;
  error: string | null;
}

export interface SyncStatusDto {
  enabled: boolean;
  /** "hh:mm:ss" */
  interval: string;
  nextRunAt: string | null;
  vehicleCount: number;
  recentRuns: SyncRunDto[];
}

// ---- Load tests ----
export type LoadTestModeState = 'Off' | 'Changing' | 'On' | 'Incomplete';
export type LoadTestStatus = 'Preparing' | 'Running' | 'Completed' | 'Stopped' | 'Failed';

/** null means no limit. */
export interface HardwareLimitDto {
  name: string;
  cpus: number | null;
  memoryMb: number | null;
}

export interface LoadTestModeDto {
  state: LoadTestModeState;
  problem: string | null;
  maxCpus: number;
  maxMemoryMb: number;
  limits: HardwareLimitDto[];
}

export interface LoadTestDto {
  id: number;
  status: LoadTestStatus;
  reason: string | null;
  stopRequested: boolean;
  targetRate: number;
  durationMinutes: number;
  limits: HardwareLimitDto[];
  startedAt: string;
  endedAt: string | null;
  elapsedSeconds: number;
  sent: number;
  failed: number;
  dropped: number;
  reachedRate: number;
  /** p95Ms and p99Ms are null when no request of this kind succeeded. */
  responseTimes: { kind: string; p95Ms: number | null; p99Ms: number | null }[];
  syncRan: 'Yes' | 'No' | 'Unknown';
  isActive: boolean;
}

export interface LoadTestOverviewDto {
  mode: LoadTestModeDto;
  /** Newest first, the running one included. */
  tests: LoadTestDto[];
}

// ---- Figures about all companies (Agency and Manufacturer) ----
export interface MarketSalesDto {
  vehiclesSold: number;
  salesValue: number;
  /** The 5 that sold the most vehicles, best first. */
  top: { name: string; vehiclesSold: number; salesValue: number }[];
}

export interface MarketStockDto {
  name: string;
  vehiclesInStock: number;
}

// ---- Sales ----
export type OrderStatus = 'Pending' | 'Completed' | 'Failed';

export interface OrderDto {
  id: number;
  importedVehicleId: number;
  customerId: number;
  amount: number;
  status: OrderStatus;
  paymentId: number | null;
  failureReason: string | null;
  createdAt: string;
  completedAt: string | null;
}

// ---- Payment ----
export type PaymentStatus = 'Charged' | 'Declined';
export type PaymentMode = 'Approve' | 'Decline' | 'Slow' | 'ChargeThenHang';

export interface PaymentDto {
  id: number;
  orderId: number;
  amount: number;
  status: PaymentStatus;
  createdAt: string;
}
