import type { ServiceStatus } from '../service';

export interface ServiceCustomer {
  id: string;
  name: string;
  idNumber: string;
  phone: string | null;
  email: string | null;
  city: string | null;
  createdAt: string;
}

export interface ServiceCustomerHistory {
  customer: ServiceCustomer;
  address: string | null;
  orders: { id: string; code: string; device: string; issue: string; receivedAt: string; status: ServiceStatus }[];
}
