export type ServiceStatus =
  'Received' | 'Diagnosing' | 'PendingApproval' | 'Repairing' | 'ReadyForDelivery' | 'Delivered';

export type DeliveryPayment = 'PaidAtCashier' | 'SupervisorAuthorized' | 'Warranty';

export interface ServiceOrderItem {
  id: string;
  code: string;
  deviceType: string;
  brand: string;
  model: string;
  serialNumber: string;
  customerId: string;
  customerName: string;
  technicianId: string;
  technicianName: string;
  status: ServiceStatus;
  receivedAt: string;
  deliveredAt: string | null;
}

export interface ServiceSummary {
  inProcess: number;
  readyForDelivery: number;
  deliveredThisMonth: number;
  myOpen: number;
  myReady: number;
  byStatus: Record<ServiceStatus, number>;
  myOrders: ServiceOrderItem[];
}

export interface PersonRef {
  id: string;
  name: string;
}

export interface Requirement {
  key: string;
  title: string;
  description: string;
  done: boolean;
}

export interface CustomerRef {
  acceptsWhatsApp: boolean;
  consentAnswered: boolean;
  prefersCall: boolean;
  receivers: string[];
  approverEmails: string[];
  id: string;
  name: string;
  idNumber: string;
  phone: string | null;
  email: string | null;
  city: string | null;
}

export interface QuoteTotals {
  subtotal: number; rate: number; tax: number; total: number; paid: number; balance: number;
}
export interface QuoteVersion {
  number: number; answeredAt: string | null; state: string; sentAt: string; proposal: string; totals: QuoteTotals;
  lines: { description: string; quantity: number; unitPrice: number; amount: number; labor: boolean }[];
}
export interface ServiceOrderDetail {
  noticePending: boolean;
  promised: string | null;
  priority: 'Normal' | 'Urgente';
  cancellationReason: string | null;
  waitingForParts: boolean;
  revision: number;
  openedAt: string | null;
  warrantyUntil: string | null;
  steps: string[];
  paymentMethods: string[];
  method: string | null;
  receivedAmount: number | null;
  hasSignature: boolean;
  customerSince: string;
  previous: { id: string; code: string; receivedAt: string; paymentState: string }[];
  photos: { id: string; label: string }[];
  hasSecret: boolean;
  activity: { at: string; kind: string; text: string; by: string; visible: boolean; receipt?: string; readAt?: string; trackingOpenedAt?: string; unseen?: boolean; manualPhone?: string; manual?: string }[];
  totals: QuoteTotals;
  quoteState: string;
  quoteToken: string | null;
  versions: QuoteVersion[];
  id: string;
  code: string;
  status: ServiceStatus;
  nextStatus: ServiceStatus | null;
  customer: CustomerRef;
  deviceType: string;
  brand: string;
  model: string;
  serialNumber: string;
  accessories: string;
  condition: string;
  reportedIssue: string;
  receivedAt: string;
  receivedBy: PersonRef;
  technician: PersonRef;
  diagnosis: string;
  workPerformed: string;
  serviceCost: number;
  readyAt: string | null;
  deliveredAt: string | null;
  deliveredBy: PersonRef | null;
  receiverName: string | null;
  receiverIdNumber: string | null;
  payment: DeliveryPayment | null;
  deliveryNote: string | null;
  notes: { text: string; at: string; by: string }[];
  statusChanges: { status: ServiceStatus; at: string; by: string }[];
  canEditLines: boolean;
  parts: { id: string; productId: string | null; code: string; name: string; quantity: number; unitPrice: number;
    labor: boolean; amount: number; available: number; expected: string | null; confirmed: boolean }[];
  attachments: { id: string; fileName: string; at: string; by: string }[];
  requirements: Requirement[];
  reviewFee?: number | null;
  estimatedCost: number | null;
  advancePaid: number;
  advanceMethod: string | null;
  observations: string | null;
  serviceValue: number;
  balance: number;
}

export interface ServiceFormOptions {
  technicians: PersonRef[];
  customers: CustomerRef[];
  parts: { id: string; code: string; name: string; category: string }[];
  deliveryRequirements: Requirement[];
}
export interface ReceiveEquipment {
  customerId: string | null;
  newCustomer: {
    name: string;
    idNumber: string;
    personType: 'Natural' | 'Legal';
    phone: string | null;
    email: string | null;
    city: string | null;
  } | null;
  deviceType: string;
  brand: string;
  model: string;
  serialNumber: string;
  accessories: string;
  condition: string;
  reportedIssue: string;
  technicianId: string;
  estimatedCost: number | null;
  advancePaid: number | null;
  advanceMethod: string | null;
  observations: string | null;
}

export interface ServiceOrdersQuery {
  search?: string;
  status?: ServiceStatus | '';
  technicianId?: string;
  mine?: boolean;
  serial?: string;
}

export interface SaveServiceWork {
  diagnosis: string;
  workPerformed: string;
  serviceCost: number;
}

export interface DeliverServiceOrder {
  method?: string; amount?: number; signature?: string;
  checkedKeys: string[];
  receiverName: string;
  receiverIdNumber: string;
  payment: DeliveryPayment;
  note: string | null;
}
