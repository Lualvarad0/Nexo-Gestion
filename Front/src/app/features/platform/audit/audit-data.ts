import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import {
  LucideBan, LucideBuildingComplex, LucideDatabaseBackup, LucideDownload, LucideKeyRound, LucideLock, LucideLockKeyhole, LucideLogIn, LucideLogOut,
  LucideMailPlus, LucidePackage, LucidePause, LucidePlay, LucideRocket, LucideServerCog, LucideShieldCheck, LucideShieldUser, LucideSmartphone,
  LucideSquarePen, LucideTimer, LucideTrash, LucideUserRoundCog, type LucideIconData,
} from '@lucide/angular';

export interface AuditItem {
  id: string; at: string; person: string; verb: string; object: string | null; action: string; category: string;
  companyId: string | null; companyName: string | null; companyInitials: string | null; companyColor: string | null;
  reason: string | null; result: string; ip: string | null; device: string | null; sensitive: boolean; automatic: boolean; attempts: number;
}
export interface AuditPageData { items: AuditItem[]; next: string | null; counts: Record<string, number> | null; anyRecord: boolean }
export interface AuditDetailData {
  item: AuditItem; description: string; changes: { field: string; before: string | null; after: string | null }[];
  firstAttemptAt: string | null; seal: { seq: number; hash: string; previousHash: string; intact: boolean } | null;
}
export interface AuditOptions { people: { id: string; name: string }[]; companies: { id: string; name: string }[] }
export interface SupportSession {
  id: string; companyId: string; companyName: string; companyInitials: string | null; companyColor: string | null; person: string; reason: string;
  ticket: string | null; readOnly: boolean; startedAt: string; expiresAt: string; endedAt: string | null; state: 'abierta' | 'cerrada' | 'vencida'; minutes: number;
}
export interface AuditIntegrityData {
  intact: boolean | null; problem: string | null; checkedAt: string | null; total: number; oldestAt: string | null; series: number[];
}
interface Indicator { value: number; series: number[] }
export interface AuditSummary {
  now: string; days: number; people: number; actions: Indicator; sensitive: Indicator; support: Indicator; supportMinutes: number; failed: Indicator;
  activity: { from: string; normal: number; sensitive: number }[]; categories: Record<string, number>;
  authors: { name: string; userId: string | null; role: string; lastAt: string; count: number }[];
  security: {
    failed: number; blockedAddresses: number; newDevices: number; accepted: number; blockedAccounts: number;
    addresses: { ip: string; attempts: number; target: string | null; blocked: boolean; lastAt: string }[];
    devices: { id: string; person: string; device: string; at: string }[];
  };
  sessions: SupportSession[]; openSessions: SupportSession[]; integrity: AuditIntegrityData;
}
export interface AuditFilters {
  texto?: string; desde?: string; hasta?: string; persona?: string; empresa?: string; categoria?: string; sensibles?: boolean; ocultarAutomaticas?: boolean;
}
export interface DashboardLayout { order: string[]; hidden: string[]; widths: Record<string, number> }

@Injectable({ providedIn: 'root' })
export class AuditApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/plataforma/auditoria';

  list(filters: AuditFilters, cursor?: string) {
    return this.http.get<AuditPageData>(this.root, { params: this.params({ ...filters, cursor }) });
  }
  detail(id: string) { return this.http.get<AuditDetailData>(`${this.root}/${id}`); }
  options() { return this.http.get<AuditOptions>(`${this.root}/opciones`); }
  summary(dias: number) { return this.http.get<AuditSummary>(`${this.root}/resumen`, { params: { dias } }); }
  export(filters: AuditFilters) {
    return this.http.get(`${this.root}/exportar`, { params: this.params(filters), responseType: 'blob', observe: 'response' });
  }
  layout() { return this.http.get<DashboardLayout>('/api/perfil/tableros/auditoria'); }
  saveLayout(layout: DashboardLayout) { return this.http.put<void>('/api/perfil/tableros/auditoria', layout); }
  resetLayout() { return this.http.delete<void>('/api/perfil/tableros/auditoria'); }
  verify() { return this.http.post<AuditIntegrityData>(`${this.root}/verificar`, null); }
  closeSupport(id: string) { return this.http.post<void>(`${this.root}/soporte/${id}/cerrar`, null); }

  private params(values: object): HttpParams {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(values)) if (value) params = params.set(key, String(value));
    return params;
  }
}

export interface AuditLook { key: string; label: string; tone: string; icon: LucideIconData }

export const AUDIT_CATEGORIES: AuditLook[] = [
  { key: 'altas', label: 'Altas e invitaciones', tone: 'b', icon: LucideMailPlus.icon },
  { key: 'soporte', label: 'Accesos de soporte', tone: 'r', icon: LucideShieldUser.icon },
  { key: 'suspensiones', label: 'Suspensiones y reactivaciones', tone: 'a', icon: LucidePause.icon },
  { key: 'datos', label: 'Cambios de datos', tone: 'v', icon: LucideSquarePen.icon },
  { key: 'seguridad', label: 'Seguridad y roles', tone: 't', icon: LucideLock.icon },
  { key: 'sistema', label: 'Sistema', tone: 'n', icon: LucideServerCog.icon },
];
const LOOKS = new Map(AUDIT_CATEGORIES.map((c) => [c.key, c]));
export const lookOf = (category: string): AuditLook => LOOKS.get(category) ?? AUDIT_CATEGORIES[5];

const ACTION_ICONS: Record<string, LucideIconData> = {
  'login.succeeded': LucideLogIn.icon, 'login.failed': LucideKeyRound.icon, 'login.blocked': LucideLockKeyhole.icon, 'device.new': LucideSmartphone.icon,
  'admin.bootstrapped': LucideUserRoundCog.icon, 'member.role_changed': LucideUserRoundCog.icon, 'member.operational_role_changed': LucideUserRoundCog.icon,
  'company.created': LucideBuildingComplex.icon, 'company.plan_changed': LucidePackage.icon, 'company.suspended': LucidePause.icon,
  'company.reactivated': LucidePlay.icon, 'company.activated': LucidePlay.icon, 'company.test_space.purged': LucideTrash.icon, 'invitation.revoked': LucideBan.icon,
  'support.extended': LucideTimer.icon, 'support.ended': LucideLogOut.icon, 'system.deployed': LucideRocket.icon,
  'backup.created': LucideDatabaseBackup.icon, 'backup.failed': LucideDatabaseBackup.icon, 'audit.verified': LucideShieldCheck.icon, 'audit.exported': LucideDownload.icon,
};
export const iconOf = (item: AuditItem): LucideIconData => ACTION_ICONS[item.action] ?? lookOf(item.category).icon;

export const resultTone = (result: string): string => (/^(correct|exitos|cerrad)/i.test(result) ? 'g' : /^(abiert|bloque|fall|rechaz|error|alterad)/i.test(result) ? 'r' : 'a');

/* Las fechas del registro se leen siempre en hora de Ecuador, igual que los filtros del servidor. */
const ZONE = 'America/Guayaquil';
const DAY = new Intl.DateTimeFormat('en-CA', { timeZone: ZONE });
const TIME = new Intl.DateTimeFormat('es-EC', { timeZone: ZONE, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
const LONG = new Intl.DateTimeFormat('es-EC', { timeZone: ZONE, weekday: 'long', day: 'numeric', month: 'short' });
const DATE = new Intl.DateTimeFormat('es-EC', { timeZone: ZONE, day: 'numeric', month: 'short', year: 'numeric' });
const SHORT = new Intl.DateTimeFormat('es-EC', { timeZone: ZONE, weekday: 'short', day: 'numeric' });
const clean = (text: string): string => text.replace(/[.,]/g, '');

export const dayKey = (at: string | number | Date): string => DAY.format(new Date(at));
export const daysAgo = (days: number): string => dayKey(Date.now() - days * 86_400_000);
export const timeOf = (at: string): string => TIME.format(new Date(at));
export const dateOf = (at: string): string => clean(DATE.format(new Date(at)));
export const shortDay = (at: string): string => clean(SHORT.format(new Date(at)));
export function dayTitle(at: string): string {
  const key = dayKey(at);
  const name = clean(LONG.format(new Date(at)));
  return key === daysAgo(0) ? `Hoy · ${name}` : key === daysAgo(1) ? `Ayer · ${name}` : key.slice(0, 4) === daysAgo(0).slice(0, 4) ? name : dateOf(at);
}
export function when(at: string): string {
  const key = dayKey(at);
  return `${key === daysAgo(0) ? 'hoy' : key === daysAgo(1) ? 'ayer' : dateOf(at)} ${timeOf(at)}`;
}
export const plural = (n: number, one: string, many: string): string => `${n.toLocaleString('es-EC')} ${n === 1 ? one : many}`;
export const initials = (name: string): string => name.split(/\s+/).slice(0, 2).map((w) => w[0]?.toUpperCase() ?? '').join('');
