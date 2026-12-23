import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type {
  DeliverServiceOrder,
  ReceiveEquipment,
  SaveServiceWork,
  ServiceFormOptions,
  ServiceOrderDetail,
  ServiceOrderItem,
  ServiceOrdersQuery,
  ServiceStatus,
  ServiceSummary,
} from '../../interfaces/service';

@Injectable({ providedIn: 'root' })
export class ServiceApi {
  private readonly api = inject(Api);

  summary() {
    return this.api.get<ServiceSummary>('/service/summary');
  }

  options() {
    return this.api.get<ServiceFormOptions>('/service/form-options');
  }

  orders(query: ServiceOrdersQuery) {
    return this.api.get<ServiceOrderItem[]>('/service/orders', query);
  }

  order(id: string) {
    return this.api.get<ServiceOrderDetail>(`/service/orders/${id}`);
  }

  receive(body: ReceiveEquipment) {
    return this.api.post<ServiceOrderItem>('/service/orders', body);
  }

  schedule(id: string, body: { revision: number; technician?: string; promise?: string; priority?: string; cancel?: string }) {
    return this.api.put<void>(`/service/orders/${id}/schedule`, body);
  }

  saveWork(id: string, body: SaveServiceWork) {
    return this.api.put<void>(`/service/orders/${id}/work`, body);
  }

  advance(id: string, status: ServiceStatus, data: { approve?: boolean; reject?: string; waiting?: boolean; revision?: number } = {}) {
    return this.api.post<void>(`/service/orders/${id}/advance`, { status, ...data });
  }

  callOutcome(id: string, text: string) {
    return this.api.post<void>(`/service/orders/${id}/calls`, { text });
  }

  addNote(id: string, text: string, visibility: 'Interna' | 'VisibleAlCliente') {
    return this.api.post<void>(`/service/orders/${id}/notes`, { text, visibility });
  }

  addPart(id: string, line: { productId?: string | null; quantity: number; description?: string; unitPrice?: number | null; labor?: boolean; step?: string; remove?: string }) {
    return this.api.post<void>(`/service/orders/${id}/parts`, line);
  }

  addAttachment(id: string, fileName: string) {
    return this.api.post<void>(`/service/orders/${id}/attachments`, { fileName });
  }

  setCheck(id: string, key: string, done: boolean) {
    return this.api.put<void>(`/service/orders/${id}/checks/${key}`, { done });
  }

  deliver(id: string, body: DeliverServiceOrder) {
    return this.api.post<void>(`/service/orders/${id}/deliver`, body);
  }

  sendApprovalReminder(id: string) {
    return this.api.post<void>(`/service/orders/${id}/approval-reminder`);
  }

  sendPickupReminder(id: string) {
    return this.api.post<void>(`/service/orders/${id}/pickup-reminder`);
  }
}
