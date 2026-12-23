import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { PlatformAttention } from '../../../api/platform';
import type { CompanyPlan, CompanyStatus } from '../../../interfaces/platform';
import type { TicketStatus } from '../../support/support-api';
import type { AuditItem } from '../audit/audit-data';

export interface PanelKpi { value: number; previous: number | null; series: number[] }
export interface PanelMonth { year: number; month: number; amount: number; companies: number }
export interface PanelCompany { id: string; name: string; status: CompanyStatus; orders: number; users: number }
export interface PanelFunnel { created: number; accepted: number; firstCustomer: number; firstOrder: number; weekly: number; expiredInvitations: number }
export interface PanelHeatmap { days: number; cells: number[][] }
export interface PanelData {
  panel: {
    now: string;
    range: { key: string; from: string; to: string; days: number };
    totals: { companies: number; companiesInUse: number; registeredUsers: number; staleTickets: number; responseHours: number | null };
    kpis: { companies: PanelKpi; income: PanelKpi | null; users: PanelKpi; orders: PanelKpi; support: PanelKpi; seriesUnit: string };
    income: PanelMonth[];
    plans: { plan: CompanyPlan; companies: number; price: number | null; income: number | null }[];
    ranking: PanelCompany[];
    heatmap: PanelHeatmap;
    funnel: PanelFunnel;
    tickets: { id: string; code: string; subject: string; company: string; initials: string; color: string; status: TicketStatus; updatedAt: string; unread: boolean }[];
    audit: AuditItem[];
  };
  attention: PlatformAttention[];
  system: { working: number; warning: number; down: number; sampledAt: string | null; issues: { id: string; name: string; state: string }[] };
}

export type PanelRange = { key: 'hoy' | '7d' | '30d' | '12m' } | { key: 'personalizado'; from: string; to: string };

@Injectable({ providedIn: 'root' })
export class PanelApi {
  private readonly http = inject(HttpClient);
  load(range: PanelRange) {
    return this.http.get<PanelData>('/api/plataforma/panel', {
      params: { rango: range.key, ...(range.key === 'personalizado' ? { desde: range.from, hasta: range.to } : {}) },
    });
  }
}

const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
export const monthName = (month: number): string => MONTHS[month - 1];
export const shortMonth = (month: number): string => MONTHS[month - 1].slice(0, 3);
export const number = (n: number): string => n.toLocaleString('es-EC');
export const money = (n: number): string => (n < 0 ? '−$' : '$') + Math.abs(n).toLocaleString('es-EC', { maximumFractionDigits: 2 });
