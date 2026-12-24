import type { CompanyItem, PlatformPlan } from '../../../interfaces/platform';
import { price, shortDate } from './plan-text';

export type PlanFilter = 'all' | 'limit' | 'courtesy' | 'trial' | 'suspended';
export interface PlanTag { tone: 'c' | 'g' | 'l' | 's' | 'p'; label: string }

/** Lugares ocupados: personas con acceso más invitaciones vigentes. Es lo que cuenta el servidor para el límite. */
export const used = (c: Pick<CompanyItem, 'users' | 'pendingInvitations'>): number => c.users + c.pendingInvitations;

export const isOver = (c: CompanyItem): boolean => !!c.plan && !!c.limitState && c.limitState !== 'Ok';
/** Paga su plan: activa y sin cortesía ni prueba. */
export const pays = (c: CompanyItem): boolean => c.status === 'Active' && c.subscription?.payment === 'Paid';

export function matches(c: CompanyItem, filter: PlanFilter): boolean {
  if (filter === 'limit') return isOver(c);
  if (filter === 'courtesy') return c.subscription?.payment === 'Courtesy';
  if (filter === 'trial') return c.subscription?.payment === 'Trial';
  return filter === 'all' || c.status === 'Suspended';
}

export function tags(c: CompanyItem): PlanTag[] {
  const result: PlanTag[] = [];
  if (c.subscription?.payment === 'Courtesy') result.push({ tone: 'c', label: 'Cortesía' });
  if (c.subscription?.payment === 'Trial') result.push({ tone: 'p', label: 'Prueba' });
  if (c.limitState === 'Grace') result.push({ tone: 'g', label: 'En gracia' });
  if (c.limitState === 'GraceEnded') result.push({ tone: 'g', label: 'Gracia terminada' });
  if (c.plan && c.limitState === 'AtLimit') result.push({ tone: 'l', label: 'Al límite' });
  if (c.status === 'Suspended') result.push({ tone: 's', label: 'Suspendida' });
  return result;
}

const ago = (iso: string, now: number): string => {
  const days = Math.floor((now - Date.parse(iso)) / 86_400_000);
  return days < 1 ? 'hoy' : days === 1 ? 'hace 1 día' : `hace ${days} días`;
};

/** El próximo aniversario mensual de `since` a partir de hoy. El 31 cae en el último día del mes corto. */
export function nextCharge(since: string, today: string): string {
  const [, , day] = since.slice(0, 10).split('-').map(Number);
  const [y, m] = today.split('-').map(Number);
  for (let i = 0; ; i++) {
    const last = new Date(Date.UTC(y, m + i, 0));
    const date = new Date(Date.UTC(last.getUTCFullYear(), last.getUTCMonth(), Math.min(day, last.getUTCDate()))).toISOString().slice(0, 10);
    if (date >= today && date > since.slice(0, 10)) return date;
  }
}

/** Lo que dice la columna de cobro: próximo cobro, hasta cuándo no paga o por qué no está activa. */
export function chargeText(c: CompanyItem, plan: PlatformPlan | undefined, billing: boolean, today: string, now = Date.now()): { text: string; tone: '' | 'v' | 'r' } {
  if (c.status === 'Pending') {
    if (c.invitation === 'Expired') return { text: 'Invitación vencida', tone: 'r' };
    if (c.invitation === 'Pending' && c.invitationSentAt) return { text: `Por activar · invitación ${ago(c.invitationSentAt, now)}`, tone: '' };
    return { text: 'Por activar · sin invitación', tone: '' };
  }
  const s = c.subscription;
  if (!s || !plan) return { text: 'Sin plan asignado', tone: 'r' };
  const ended = !!s.until && s.until < today;
  if (s.payment === 'Trial') return { text: s.until ? `Prueba · ${ended ? 'terminó' : 'termina'} ${shortDate(s.until, today)}` : 'Prueba', tone: ended ? 'r' : 'v' };
  if (s.payment === 'Courtesy') {
    if (!s.until) return { text: 'Sin costo, sin fecha', tone: 'v' };
    return { text: ended ? `Cortesía · terminó ${shortDate(s.until, today)}` : `Sin costo hasta ${shortDate(s.until, today)}`, tone: ended ? 'r' : 'v' };
  }
  if (c.status === 'Suspended') return { text: 'Sin cobro mientras siga suspendida', tone: '' };
  return { text: `${price(plan.monthlyPrice)} · ${billing ? shortDate(nextCharge(s.since, today), today) : 'al activar cobros'}`, tone: '' };
}
