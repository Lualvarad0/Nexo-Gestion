import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type {
  CompleteVisit,
  CreateVisit,
  CreateVisitFollowUp,
  RescheduleVisit,
  Visit,
  VisitOptions,
  VisitProgress,
  VisitQuery,
  VisitsSummary,
} from '../../interfaces/visits';

@Injectable({ providedIn: 'root' })
export class VisitsApi {
  private readonly api = inject(Api);

  list(query: VisitQuery) {
    return this.api.get<Visit[]>('/visits', { ...query });
  }

  summary(assignedUserId?: string, province?: string) {
    return this.api.get<VisitsSummary>('/visits/summary', { assignedUserId, province });
  }

  mine() {
    return this.api.get<Visit[]>('/visits/mine');
  }

  get(id: string) {
    return this.api.get<Visit>(`/visits/${id}`);
  }

  options() {
    return this.api.get<VisitOptions>('/visits/options');
  }

  create(body: CreateVisit) {
    return this.api.post<string>('/visits', body);
  }

  start(id: string) {
    return this.api.post<void>(`/visits/${id}/start`);
  }

  progress(id: string, body: VisitProgress) {
    return this.api.post<void>(`/visits/${id}/progress`, body);
  }

  complete(id: string, body: CompleteVisit) {
    return this.api.post<void>(`/visits/${id}/complete`, body);
  }

  reschedule(id: string, body: RescheduleVisit) {
    return this.api.post<void>(`/visits/${id}/reschedule`, body);
  }

  cancel(id: string, reason: string) {
    return this.api.post<void>(`/visits/${id}/cancel`, { reason });
  }

  attach(id: string, fileName: string) {
    return this.api.post<void>(`/visits/${id}/attachments`, { fileName });
  }

  followUp(id: string, body: CreateVisitFollowUp) {
    return this.api.post<void>(`/visits/${id}/follow-ups`, body);
  }
}
