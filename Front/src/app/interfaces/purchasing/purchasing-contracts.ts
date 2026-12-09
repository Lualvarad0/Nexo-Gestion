export type PurchaseStatus = 'Draft' | 'Sent' | 'PartiallyReceived' | 'Received' | 'Cancelled';

export type OrderStatus = 'Confirmed' | 'ReadyForDispatch' | 'Delivered' | 'Cancelled' | 'Late';

export interface Supplier {
  id: string;
  name: string;
  taxId: string | null;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  paymentTerms: string;
  openOrders: number;
  purchasedThisYear: number;
}

export interface PurchaseLine {
  productId: string;
  code: string;
  name: string;
  tracksSerial: boolean;
  quantity: number;
  unitCost: number;
  received: number;
  pending: number;
}

export interface PurchaseOrder {
  id: string;
  code: string;
  supplierId: string;
  supplier: string;
  locationId: string;
  location: string;
  createdAt: string;
  expectedOn: string | null;
  status: PurchaseStatus;
  total: number;
  notes: string | null;
  lines: PurchaseLine[];
}

export interface Reception {
  id: string;
  code: string;
  receivedAt: string;
  order: string;
  supplier: string;
  location: string;
  by: string;
  document: string | null;
  lines: { name: string; quantity: number; serials: string[] }[];
}

export interface PurchasingSummary {
  openOrders: number;
  pendingValue: number;
  purchasedThisMonth: number;
  receptions: number;
  customerOrders: number;
  unitsToDeliver: number;
  byStatus: { name: string; value: number }[];
  bySupplier: { name: string; value: number }[];
}

export interface CustomerOrder {
  id: string;
  code: string;
  customerId: string;
  customer: string;
  requiredOn: string;
  status: OrderStatus;
  scheduledDeliveryOn: string | null;
  total: number;
  paid: number;
  balance: number;
  units: number;
  reservedUnits: number;
  notes: string | null;
  createdAt: string;
  lines: {
    productId: string;
    code: string;
    name: string;
    quantity: number;
    unitPrice: number;
    reserved: number;
  }[];
  payments: { amount: number; method: string; at: string; by: string }[];
}

export type SaveSupplier = Omit<Supplier, 'id' | 'openOrders' | 'purchasedThisYear'>;

export interface CreatePurchaseOrder {
  supplierId: string;
  locationId: string;
  expectedOn: string | null;
  notes: string | null;
  send: boolean;
  lines: { productId: string; quantity: number; unitCost: number | null }[];
}

export interface ReceivePurchaseOrder {
  locationId: string;
  document: string | null;
  lines: { productId: string; quantity: number; serials: string[] }[];
}

export interface CreateCustomerOrder {
  customerId: string;
  requiredOn: string;
  reserve: boolean;
  initialPayment: number | null;
  paymentMethod: string | null;
  notes: string | null;
  lines: { productId: string; quantity: number; unitPrice: number | null }[];
}

export interface CustomerLookupItem {
  id: string;
  name: string;
  idNumber: string;
}
