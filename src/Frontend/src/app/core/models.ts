// Shapes of the SupaDupa APIs. Enums are serialized as strings (JsonStringEnumConverter).

export type ServiceName = 'identity' | 'manufacturer' | 'agency';

export type AccountRole = 'Manufacturer' | 'Agency';
export type VehicleType = 'Motorcycle' | 'Car';
export type VehicleStatus = 'Available' | 'Sold';
export type BuyRequestStatus = 'Pending' | 'Accepted' | 'Rejected';
export type ImportedVehicleStatus = 'InStock' | 'Sold';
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
