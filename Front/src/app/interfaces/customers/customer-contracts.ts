import type { ServiceStatus } from '../service';

export interface CustomerItem {
  incomplete: boolean;
  acceptsWhatsApp: boolean;
  id: string;
  name: string;
  idNumber: string;
  personType: PersonTypeKey;
  size: CompanySizeKey;
  relationship: string;
  segment: SegmentKey;
  city: string | null;
  createdAt: string;
  purchased: number;
  balance: number;
  lastPurchase: string | null;
}

export interface FollowUp {
  id: string;
  code: string;
  customerId: string;
  customerName: string;
  description: string;
  responsibleId: string;
  responsible: string;
  dueOn: string;
  origin: string;
  status: FollowUpStatusKey;
}

export interface CustomerDetail extends CustomerItem {
  address: string | null;
  phone: string | null;
  email: string | null;
  contactName: string | null;
  notes: { text: string; at: string; by: string }[];
  serviceOrders: {
    id: string;
    code: string;
    device: string;
    issue: string;
    receivedAt: string;
    status: ServiceStatus;
  }[];
  followUps: FollowUp[];
  sales: {
    id: string;
    invoice: string;
    soldAt: string;
    items: string;
    total: number;
    balance: number;
    paymentStatus: 'Paid' | 'Pending' | 'Overdue';
  }[];
  orders: {
    id: string;
    code: string;
    items: string;
    requiredOn: string;
    status: 'Confirmed' | 'ReadyForDispatch' | 'Delivered' | 'Cancelled' | 'Late';
  }[];
}

export interface SaveCustomer {
  name: string;
  idNumber: string;
  personType: PersonTypeKey;
  size: CompanySizeKey;
  relationship: string;
  segment: SegmentKey;
  city: string | null;
  address: string | null;
  phone: string | null;
  email: string | null;
  contactName: string | null;
}

export interface NamedValue {
  name: string;
  value: number;
}

export interface CustomerSegments {
  byPersonType: NamedValue[];
  bySize: NamedValue[];
  byRelationship: NamedValue[];
  relationships: string[];
  matrix: { relationship: string; size: CompanySizeKey | null; natural: boolean; count: number }[];
}

export interface CustomersSummary {
  total: number;
  legal: number;
  natural: number;
  new: number;
  inactive: number;
  byRelationship: NamedValue[];
  newPerMonth: NamedValue[];
  pendingFollowUps: FollowUp[];
}

export interface CustomerFilters {
  search?: string;
  personType?: string;
  size?: string;
  relationship?: string;
  segment?: string;
}

export interface Person {
  id: string;
  name: string;
  role: string;
}
export type PersonTypeKey = 'Natural' | 'Legal';

export type CompanySizeKey = 'None' | 'Micro' | 'Small' | 'Medium' | 'Large';

export type SegmentKey = 'Regular' | 'New' | 'Inactive';

export type FollowUpStatusKey = 'Pending' | 'Overdue' | 'Done';

export interface CreateFollowUp {
  customerId: string;
  description: string;
  responsibleId: string;
  dueOn: string;
  origin: string | null;
}
