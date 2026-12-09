import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type {
  CreateFollowUp,
  CustomerDetail,
  CustomerFilters,
  CustomerItem,
  CustomerSegments,
  CustomersSummary,
  FollowUp,
  Person,
  SaveCustomer,
} from '../../interfaces/customers';

@Injectable({ providedIn: 'root' })
export class CustomersApi {
  private readonly api = inject(Api);

  list(filters: CustomerFilters) {
    return this.api.get<CustomerItem[]>('/customers', { ...filters });
  }

  summary(relationship?: string, personType?: string) {
    return this.api.get<CustomersSummary>('/customers/summary', { relationship, personType });
  }

  segments() {
    return this.api.get<CustomerSegments>('/customers/segments');
  }

  relationships() {
    return this.api.get<string[]>('/customers/relationships');
  }

  addRelationship(name: string) {
    return this.api.post<void>('/customers/relationships', { name });
  }

  get(id: string) {
    return this.api.get<CustomerDetail>(`/customers/${id}`);
  }

  save(id: string | null, body: SaveCustomer) {
    return id
      ? this.api.put<CustomerItem>(`/customers/${id}`, body)
      : this.api.post<CustomerItem>('/customers', body);
  }

  addNote(id: string, text: string) {
    return this.api.post<void>(`/customers/${id}/notes`, { text });
  }

  people() {
    return this.api.get<Person[]>('/customers/people');
  }

  followUps(customerId?: string, pendingOnly = false) {
    return this.api.get<FollowUp[]>('/customers/follow-ups', { customerId, pendingOnly });
  }

  createFollowUp(body: CreateFollowUp) {
    return this.api.post<void>('/customers/follow-ups', body);
  }

  completeFollowUp(id: string) {
    return this.api.post<void>(`/customers/follow-ups/${id}/complete`);
  }
}
