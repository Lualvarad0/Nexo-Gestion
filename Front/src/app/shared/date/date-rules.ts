import { addDays, addMonths, format, startOfMonth, weekday, yearOf, type Iso } from './date-math';

/** Tipo de fecha según el campo. La API valida los mismos límites (`DateRules.cs`). */
export type DateRule =
  /** Nacimiento: hace 100 años → hoy. */
  | 'nacimiento'
  /** Compra del equipo o factura de compra: 2000 → hoy. */
  | 'compra'
  /** Gastos, pagos y caja: inicio del mes anterior → hoy. */
  | 'caja'
  /** Entregas, retiros, devoluciones y compras por llegar: hoy → 6 meses. */
  | 'entrega'
  /** Visitas, recordatorios y tomas programadas: hoy → 3 meses. */
  | 'visita'
  /** Reuniones, eventos y festivos de la empresa: hoy → 1 año. */
  | 'agenda'
  /** Garantía, validez del presupuesto y próximo mantenimiento: hoy → 5 años. */
  | 'plazo'
  /** Filtros y reportes: 2020 → hoy. */
  | 'reporte'
  /** Fecha libre de un campo propio de la empresa: 2000 → 5 años. */
  | 'libre';

export interface DateLimits { min: Iso; max: Iso }
export interface DateShortcut { label: string; date: Iso }
export interface RangeShortcut { label: string; from: Iso; to: Iso }

export function limitsOf(rule: DateRule, now: Iso): DateLimits {
  switch (rule) {
    case 'nacimiento': return { min: addMonths(now, -1200), max: now };
    case 'compra': return { min: '2000-01-01', max: now };
    case 'caja': return { min: addMonths(startOfMonth(now), -1), max: now };
    case 'entrega': return { min: now, max: addMonths(now, 6) };
    case 'visita': return { min: now, max: addMonths(now, 3) };
    case 'agenda': return { min: now, max: addMonths(now, 12) };
    case 'plazo': return { min: now, max: addMonths(now, 60) };
    case 'reporte': return { min: '2020-01-01', max: now };
    case 'libre': return { min: '2000-01-01', max: addMonths(now, 60) };
  }
}

export function shortcutsOf(rule: DateRule, now: Iso): DateShortcut[] {
  switch (rule) {
    case 'nacimiento': case 'libre': return [];
    case 'compra': case 'caja': case 'reporte': return [{ label: 'Hoy', date: now }, { label: 'Ayer', date: addDays(now, -1) }];
    case 'entrega': return [{ label: 'Mañana', date: addDays(now, 1) }, { label: 'En 3 días', date: addDays(now, 3) }, { label: 'En 1 semana', date: addDays(now, 7) }];
    case 'visita': case 'agenda': return [{ label: 'Mañana', date: addDays(now, 1) }, { label: 'Próximo lunes', date: addDays(now, 7 - weekday(now)) }];
    case 'plazo': return [{ label: '3 meses', date: addMonths(now, 3) }, { label: '6 meses', date: addMonths(now, 6) }, { label: '1 año', date: addMonths(now, 12) }];
  }
}

export function rangeShortcuts(now: Iso): RangeShortcut[] {
  const month = startOfMonth(now);
  return [
    { label: 'Hoy', from: now, to: now },
    { label: 'Últimos 7 días', from: addDays(now, -6), to: now },
    { label: 'Últimos 30 días', from: addDays(now, -29), to: now },
    { label: 'Este mes', from: month, to: now },
    { label: 'Mes pasado', from: addMonths(month, -1), to: addDays(month, -1) },
    { label: 'Este año', from: `${yearOf(now)}-01-01`, to: now },
  ];
}

/** Por qué no se puede usar la fecha, o `null` si está dentro de los límites. */
export function limitError(date: Iso, { min, max }: DateLimits, now: Iso): string | null {
  if (date > max) return max === now ? 'No puede ser una fecha futura' : `Máximo ${format(max)}`;
  if (date < min) return min === now ? 'No puede ser una fecha pasada' : `Mínimo ${format(min)}`;
  return null;
}
