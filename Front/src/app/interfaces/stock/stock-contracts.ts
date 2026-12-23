export interface ProductRef {
  id: string;
  code: string;
  name: string;
  category: string;
  tracksSerial: boolean;
  cost: number;
  minStock: number;
  cashPrice: number;
}

export interface LocationRef {
  id: string;
  name: string;
  branchId: string;
  branchName: string;
  type: LocationTypeKey;
}

export interface InventoryOptions {
  products: ProductRef[];
  locations: LocationRef[];
  people: { id: string; name: string }[];
}

export interface LocationDto {
  id: string;
  branchId: string;
  branchName: string;
  name: string;
  type: LocationTypeKey;
  address: string | null;
  responsible: string | null;
  isActive: boolean;
  operatedBy: string | null;
  operatorTaxId: string | null;
  operatorContact: string | null;
  operatorEmail: string | null;
  units: number;
}

export interface BranchDto {
  id: string;
  name: string;
  city: string | null;
  address: string | null;
  isActive: boolean;
  locations: LocationDto[];
}

export interface StockRow {
  productId: string;
  code: string;
  name: string;
  category: string;
  supplier: string;
  locationId: string;
  locationName: string;
  branchName: string;
  quantity: number;
  minStock: number;
  tracksSerial: boolean;
  serials: number;
  status: StockStatusKey;
}

export interface ProductOutflow {
  productId: string;
  code: string;
  name: string;
  outflow: number;
  previousOutflow: number;
  stock: number;
  minStock: number;
  coverageDays: number;
  status: StockStatusKey;
}

export interface StockSummary {
  units: number;
  value: number;
  productCount: number;
  locationCount: number;
  lowCount: number;
  monthOutflow: number;
  topOutflows: ProductOutflow[];
  toReplenish: ProductOutflow[];
  unitsByLocation: { name: string; value: number }[];
  flows: { year: number; month: number; entries: number; outflows: number }[];
}

export interface Movement {
  id: string;
  at: string;
  type: MovementTypeKey;
  productId: string;
  productName: string;
  quantity: number;
  from: string | null;
  to: string | null;
  reason: string;
  reference: string | null;
  serials: string[];
  by: string;
}

export interface ProductStock {
  photo?: string | null;
  id: string;
  code: string;
  name: string;
  category: string;
  supplier: string;
  cost: number;
  cashPrice: number;
  cardPrice: number;
  cardPriceIsManual: boolean;
  tracksSerial: boolean;
  minStock: number;
  total: number;
  status: StockStatusKey;
  locations: StockRow[];
  serialsInStock: string[];
  movements: Movement[];
}

export interface CountItem {
  scheduledFor?: string | null;
  id: string;
  code: string;
  locationName: string;
  branchName: string;
  status: CountStatusKey;
  startedAt: string;
  counter: string;
  approvedAt: string | null;
  approvedBy: string | null;
  lines: number;
  differences: number;
}

export interface CountLine {
  productId: string;
  code: string;
  name: string;
  expected: number | null;
  counted: number | null;
  difference: number | null;
  explanation: string | null;
  cost: number;
}

export interface CountDetail {
  scheduledFor?: string | null;
  canBegin?: boolean;
  id: string;
  code: string;
  locationId: string;
  locationName: string;
  branchName: string;
  status: CountStatusKey;
  blind: boolean;
  startedAt: string;
  startedBy: string;
  counter: string;
  reviewedAt: string | null;
  reviewedBy: string | null;
  approvedAt: string | null;
  approvedBy: string | null;
  canApprove: boolean;
  lines: CountLine[];
}

export interface EntryLine {
  productId: string;
  quantity: number;
  unitCost: number | null;
  serials: string[];
}

export type SaveLocation = Omit<LocationDto, 'id' | 'branchName' | 'units'>;
export type StockStatusKey = 'Available' | 'Low' | 'Out';

export type MovementTypeKey = 'Entry' | 'Exit' | 'Transfer' | 'Sale' | 'Adjustment' | 'ServiceUse' | 'SupplyUse' | 'Reserve' | 'ReleaseReservation' | 'Return';

export type CountStatusKey = 'Counting' | 'InReview' | 'Approved' | 'Scheduled' | 'Cancelled';

export type LocationTypeKey = 'Warehouse' | 'Store' | 'Premises' | 'Other';

export interface SaveBranch {
  name: string;
  city: string | null;
  address: string | null;
  isActive: boolean;
  createStore: boolean;
}

export interface StockQuery {
  search?: string;
  branchId?: string;
  locationId?: string;
  category?: string;
  status?: string;
}

export interface MovementsQuery {
  type?: string;
  productId?: string;
  locationId?: string;
  userId?: string;
}

export interface StockEntry {
  locationId: string;
  origin: string;
  document: string | null;
  lines: EntryLine[];
}

export interface StockExit {
  productId: string;
  locationId: string;
  quantity: number;
  reason: string;
  serials: string[];
  note: string | null;
}

export interface StockTransfer {
  productId: string;
  fromLocationId: string;
  toLocationId: string;
  quantity: number;
  serials: string[];
  reason: string | null;
}

export interface StartCount {
  scheduledFor?: string | null;
  locationId: string;
  counterUserId: string;
  blind: boolean;
}

export interface SaveCountLine {
  productId: string;
  counted: number | null;
  explanation: string | null;
}
