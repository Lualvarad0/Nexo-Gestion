import type { LocationRef } from '../stock';

export type SalePaymentStatus = 'Paid' | 'Pending' | 'Overdue';

export type SaleDeliveryKey = 'Delivered' | 'PendingPickup';

export interface SaleLine {
  productId: string;
  code: string;
  name: string;
  quantity: number;
  unitPrice: number;
  subtotal: number;
  serials: string[];
}

export interface Sale {
  id: string;
  invoice: string;
  soldAt: string;
  customerId: string;
  customer: string;
  customerIdNumber: string;
  relationship: string;
  locationId: string;
  location: string;
  paymentMethod: string;
  soldBy: string;
  total: number;
  paid: number;
  balance: number;
  dueOn: string;
  paymentStatus: SalePaymentStatus;
  delivery: SaleDeliveryKey;
  pickupOn: string | null;
  deliveredAt: string | null;
  receivedBy: string | null;
  customerOrder: string | null;
  lines: SaleLine[];
  payments: { amount: number; method: string; at: string; by: string; kind: string }[];
}

export interface PickupItem {
  saleId: string;
  invoice: string;
  customerId: string;
  customer: string;
  customerEmail: string | null;
  what: string;
  readyOn: string;
  days: number;
  nextReminder: string;
  pickupOn: string | null;
  response: string | null;
  seller: string;
  notices: { at: string; by: string; channel: string; to: string; note: string }[];
}

export interface SalesSummary {
  monthTotal: number;
  monthCount: number;
  previousMonthTotal: number;
  collectedThisMonth: number;
  balance: number;
  overdue: number;
  pickups: PickupItem[];
  byPaymentMethod: { name: string; value: number }[];
  byBranch: { name: string; value: number }[];
  byMonth: { year: number; month: number; sales: number; collected: number }[];
  latest: Sale[];
}

export interface Collections {
  collectedThisMonth: number;
  balance: number;
  overdue: number;
  debts: Sale[];
  payments: {
    saleId: string;
    invoice: string;
    customer: string;
    at: string;
    amount: number;
    method: string;
    kind: string;
    by: string;
  }[];
}

export interface Pickups {
  pending: PickupItem[];
  delivered: {
    saleId: string;
    invoice: string;
    customer: string;
    deliveredAt: string;
    location: string;
    receivedBy: string | null;
  }[];
  firstReminderDays: number;
  everyDays: number;
}

export interface SaleProduct {
  id: string;
  code: string;
  name: string;
  tracksSerial: boolean;
  cashPrice: number;
  cardPrice: number;
  available: number;
  stockByLocation: Record<string, number>;
}

export interface SaleOptions {
  pricing: {rate:number;included:boolean;rounding:string};
  paymentMethods:string[];
  locations: LocationRef[];
  products: SaleProduct[];
  customers: {
    id: string;
    name: string;
    idNumber: string;
    relationship: string;
    balance: number;
  }[];
  orders: {
    id: string;
    code: string;
    customerId: string;
    status: string;
    total: number;
    paid: number;
    lines: {
      productId: string;
      code: string;
      name: string;
      quantity: number;
      unitPrice: number;
      reserved: number;
    }[];
  }[];
  cardSurchargePercent: number;
  nextInvoice: string;
}

export interface CreateSale {
  finalConsumer?: boolean;
  customerId: string;
  locationId: string;
  paymentMethod: string;
  lines: { productId: string; quantity: number; serials: string[] }[];
  amountPaid: number | null;
  paidWith: string | null;
  pendingPickup: boolean;
  pickupOn: string | null;
  customerOrderId: string | null;
}

export interface SalesQuery {
  customerId?: string;
  locationId?: string;
  paymentMethod?: string;
  relationship?: string;
  from?: string;
}

export interface SalesSummaryQuery { branchId?: string; paymentMethod?: string; sellerId?: string }

export interface CreatedSale {
  id: string;
  invoice: string;
  total: number;
  balance: number;
}

export interface PickupResponse {
  channel: string;
  response: string | null;
  pickupOn: string | null;
}
