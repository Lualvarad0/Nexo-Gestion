import { todayInEcuador as today } from '../../../shared/date';
import type { CompanySubscription, PlatformPlan } from '../../../interfaces/platform';

const MONTHS = ['ene', 'feb', 'mar', 'abr', 'may', 'jun', 'jul', 'ago', 'sep', 'oct', 'nov', 'dic'];

/** «31 mar», o «31 mar 2028» cuando faltan o pasaron más de once meses y el día solo sería ambiguo. */
export function shortDate(iso: string, now = today()): string {
  const [year, month, day] = iso.slice(0, 10).split('-').map(Number);
  const [y, m] = now.split('-').map(Number);
  return `${day} ${MONTHS[month - 1]}${Math.abs((year - y) * 12 + month - m) > 11 ? ` ${year}` : ''}`;
}

/** Precio sin decimales que sobren: $39 o $39,50. */
export function price(value: number): string {
  return '$' + value.toLocaleString('es-EC', { minimumFractionDigits: Number.isInteger(value) ? 0 : 2, maximumFractionDigits: 2 });
}

export function users(limit: number | null): string {
  return limit === null ? 'sin límite' : `${limit} ${limit === 1 ? 'usuario' : 'usuarios'}`;
}

/** «$39/mes · 12 usuarios». */
export function planSummary(plan: Pick<PlatformPlan, 'monthlyPrice'>, limit: number | null): string {
  return `${price(plan.monthlyPrice)}/mes · ${users(limit)}`;
}

/** «cortesía hasta el 31 mar». */
export function termsText(s: Pick<CompanySubscription, 'payment' | 'until'>): string {
  if (s.payment === 'Paid') return 'pagado';
  return (s.payment === 'Trial' ? 'prueba' : 'cortesía') + (s.until ? ` hasta el ${shortDate(s.until)}` : ' sin fecha de término');
}
