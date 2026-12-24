import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type { CompanyInviter } from '../../interfaces/platform/platform-contracts';
import type {
  AssignPlan,
  BillingState,
  CompanyItem,
  CompanyDirectoryPage,
  CompanyStatus,
  CreateCompany,
  EmailCheck,
  PlatformDashboard,
  PlanHistoryItem,
  PlatformPlan,
  SavePlan,
  SendOwnerInvitation,
  SlugAvailability,
  UpdateCompany,
} from '../../interfaces/platform';

@Injectable({ providedIn: 'root' })
export class PlatformApi {
  private readonly api = inject(Api);

  dashboard() {
    return this.api.get<PlatformDashboard>('/platform/dashboard');
  }

  plans() {
    return this.api.get<PlatformPlan[]>('/platform/plans');
  }

  billing() {
    return this.api.get<BillingState>('/platform/plans/billing');
  }

  setBilling(active: boolean) {
    return this.api.put<BillingState>('/platform/plans/billing', { active });
  }

  setGrace(users: number, days: number) {
    return this.api.put<BillingState>('/platform/plans/grace', { users, days });
  }

  savePlan(key: string | null, body: SavePlan) {
    return key ? this.api.put<PlatformPlan>(`/platform/plans/${key}`, body) : this.api.post<PlatformPlan>('/platform/plans', body);
  }

  planHistory(id: string) {
    return this.api.get<PlanHistoryItem[]>(`/platform/companies/${id}/plan-history`);
  }

  assignPlan(id: string, body: AssignPlan) {
    return this.api.put<CompanyItem>(`/platform/companies/${id}/subscription`, body);
  }

  companies(search?: string, status?: CompanyStatus | '', createdFrom?: string, includeTestSpaces = false) {
    return this.api.get<CompanyItem[]>('/platform/companies', { search, status, createdFrom, includeTestSpaces });
  }

  companyDirectory(params: { search?: string; status?: CompanyStatus | ''; createdFrom?: string; includeTestSpaces: boolean; page: number; size: number; sort: string }) {
    return this.api.get<CompanyDirectoryPage>('/platform/companies/directory', params);
  }

  company(id: string) {
    return this.api.get<CompanyItem>(`/platform/companies/${id}`);
  }

  companyInvitations(id: string) {
    return this.api.get<CompanyInviter[]>(`/platform/companies/${id}/team/invitations`);
  }

  archiveCompany(id: string, archived: boolean, reason: string, confirmation: string) {
    return this.api.put<void>(`/platform/companies/${id}/team/archive`, { archived, reason, confirmation });
  }

  emailCheck(email: string) {
    return this.api.get<EmailCheck>('/platform/email-check', { email });
  }

  slugAvailability(slug: string) {
    return this.api.get<SlugAvailability>('/platform/companies/slug-availability', { slug });
  }

  create(body: CreateCompany) {
    return this.api.post<CompanyItem>('/platform/companies', body);
  }

  update(id: string, body: UpdateCompany) {
    return this.api.put<CompanyItem>(`/platform/companies/${id}`, body);
  }

  suspend(id: string, reason: string) {
    return this.api.post<void>(`/platform/companies/${id}/suspend`, { reason });
  }

  reactivate(id: string, note: string | null) {
    return this.api.post<void>(`/platform/companies/${id}/reactivate`, { note });
  }

  activate(id: string) {
    return this.api.post<void>(`/platform/companies/${id}/activate`);
  }

  sendInvitation(id: string, body: SendOwnerInvitation) {
    return this.api.post<CompanyItem>(`/platform/companies/${id}/owner-invitation`, body);
  }

  setInvitationQuota(id: string, limit: number | null) {
    return this.api.put<void>(`/platform/companies/${id}/team/invitation-quota`, { limit });
  }

  revokeInvitation(id: string) {
    return this.api.delete<void>(`/platform/companies/${id}/owner-invitation`);
  }
}

export interface PlatformAttention {
  type: 'support' | 'invitations' | 'capacity' | 'plan-ending' | 'suspended' | 'server-error';
  title: string;
  detail: string;
  severity: 'high' | 'medium' | 'low';
  action: string;
  targetId: string | null;
  count: number;
}
