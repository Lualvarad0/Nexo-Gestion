import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type {
  CreateCustomerOrder,
  CreatePurchaseOrder,
  CustomerLookupItem,
  CustomerOrder,
  PurchaseOrder,
  PurchasingSummary,
  ReceivePurchaseOrder,
  Reception,
  SaveSupplier,
  Supplier,
} from '../../interfaces/purchasing';

@Injectable({ providedIn: 'root' })
export class PurchasingApi {
  private readonly api = inject(Api);

  summary(supplierId?: string) {
    return this.api.get<PurchasingSummary>('/purchasing/summary', { supplierId });
  }

  suppliers() {
    return this.api.get<Supplier[]>('/purchasing/suppliers');
  }

  saveSupplier(id: string | null, body: SaveSupplier) {
    return id
      ? this.api.put<void>(`/purchasing/suppliers/${id}`, body)
      : this.api.post<void>('/purchasing/suppliers', body);
  }

  orders(status?: string, supplierId?: string) {
    return this.api.get<PurchaseOrder[]>('/purchasing/orders', { status, supplierId });
  }

  createOrder(body: CreatePurchaseOrder) {
    return this.api.post<string>('/purchasing/orders', body);
  }

  send(id: string) {
    return this.api.post<void>(`/purchasing/orders/${id}/send`);
  }

  cancel(id: string) {
    return this.api.post<void>(`/purchasing/orders/${id}/cancel`);
  }

  receive(id: string, body: ReceivePurchaseOrder) {
    return this.api.post<string>(`/purchasing/orders/${id}/receptions`, body);
  }

  receptions() {
    return this.api.get<Reception[]>('/purchasing/receptions');
  }

  customerOrders(openOnly = false, customerId?: string) {
    return this.api.get<CustomerOrder[]>('/customer-orders', { openOnly, customerId });
  }

  createCustomerOrder(body: CreateCustomerOrder) {
    return this.api.post<string>('/customer-orders', body);
  }

  addPayment(id: string, amount: number, method: string) {
    return this.api.post<void>(`/customer-orders/${id}/payments`, { amount, method });
  }

  reserve(id: string) {
    return this.api.post<void>(`/customer-orders/${id}/reserve`);
  }

  ready(id: string, scheduledOn: string | null) {
    return this.api.post<void>(`/customer-orders/${id}/ready`, { scheduledOn });
  }

  /** Clientes para elegir en un pedido (no exige permiso de Clientes). */
  customerLookup() {
    return this.api.get<CustomerLookupItem[]>('/lookups/customers');
  }

  cancelCustomerOrder(id: string) {
    return this.api.post<void>(`/customer-orders/${id}/cancel`);
  }
}
