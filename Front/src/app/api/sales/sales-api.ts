import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type {
  Collections,
  CreateSale,
  CreatedSale,
  PickupResponse,
  Pickups,
  Sale,
  SaleOptions,
  SalesQuery,
  SalesSummary,
  SalesSummaryQuery,
} from '../../interfaces/sales';

@Injectable({ providedIn: 'root' })
export class SalesApi {
  private readonly api = inject(Api);

  list(query: SalesQuery) {
    return this.api.get<Sale[]>('/sales', query);
  }

  get(id: string) {
    return this.api.get<Sale>(`/sales/${id}`);
  }

  summary(query: SalesSummaryQuery) {
    return this.api.get<SalesSummary>('/sales/summary', query);
  }

  options() {
    return this.api.get<SaleOptions>('/sales/options');
  }

  create(body: CreateSale) {
    return this.api.post<CreatedSale>('/sales', body);
  }

  collections() {
    return this.api.get<Collections>('/sales/collections');
  }

  pay(id: string, amount: number, method: string) {
    return this.api.post<void>(`/sales/${id}/payments`, { amount, method });
  }

  pickups() {
    return this.api.get<Pickups>('/sales/pickups');
  }

  remind(id: string, notifyCustomer: boolean, notifyStaff: boolean) {
    return this.api.post<void>(`/sales/${id}/reminders`, { notifyCustomer, notifyStaff });
  }

  respond(id: string, body: PickupResponse) {
    return this.api.post<void>(`/sales/${id}/response`, body);
  }

  deliver(id: string, receivedBy: string, receivedById: string) {
    return this.api.post<void>(`/sales/${id}/delivery`, { receivedBy, receivedById });
  }
}
