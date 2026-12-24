/**
 * Fechas sin hora como texto ISO (aaaa-mm-dd). Se calculan en UTC para que la zona horaria del equipo nunca las mueva un día.
 */
export type Iso = string;

export const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
export const WEEKDAYS = ['lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado', 'domingo'];

const DAY = 86_400_000;
const ECUADOR = new Intl.DateTimeFormat('en-US', { timeZone: 'America/Guayaquil', year: 'numeric', month: '2-digit', day: '2-digit' });
const two = (n: number) => String(n).padStart(2, '0');

export const build = (year: number, month: number, day: number): Iso => `${String(year).padStart(4, '0')}-${two(month)}-${two(day)}`;
const time = (iso: Iso) => Date.parse(`${iso}T00:00:00Z`);
const fromTime = (ms: number): Iso => new Date(ms).toISOString().slice(0, 10);

/** Día de hoy en Ecuador, sin importar la zona horaria del equipo. */
export function today(now: Date = new Date()): Iso {
  const part = Object.fromEntries(ECUADOR.formatToParts(now).map((p) => [p.type, p.value]));
  return `${part['year']}-${part['month']}-${part['day']}`;
}

export const yearOf = (iso: Iso) => Number(iso.slice(0, 4));
export const monthOf = (iso: Iso) => Number(iso.slice(5, 7));
export const dayOf = (iso: Iso) => Number(iso.slice(8, 10));
export const daysInMonth = (year: number, month: number) => new Date(Date.UTC(year, month, 0)).getUTCDate();
export const startOfMonth = (iso: Iso): Iso => `${iso.slice(0, 7)}-01`;
export const endOfMonth = (iso: Iso): Iso => build(yearOf(iso), monthOf(iso), daysInMonth(yearOf(iso), monthOf(iso)));

export const addDays = (iso: Iso, days: number): Iso => fromTime(time(iso) + days * DAY);

/** Suma meses; si el mes de destino es más corto, usa su último día (31 de agosto + 6 meses = 28 de febrero), igual que la API. */
export function addMonths(iso: Iso, months: number): Iso {
  const index = yearOf(iso) * 12 + monthOf(iso) - 1 + months;
  const [year, month] = [Math.floor(index / 12), (((index % 12) + 12) % 12) + 1];
  return build(year, month, Math.min(dayOf(iso), daysInMonth(year, month)));
}

/** 0 = lunes … 6 = domingo. */
export const weekday = (iso: Iso) => (new Date(time(iso)).getUTCDay() + 6) % 7;
/** Días del rango, contando los dos extremos. */
export const spanDays = (from: Iso, to: Iso) => Math.round((time(to) - time(from)) / DAY) + 1;
export const clamp = (iso: Iso, min: Iso, max: Iso): Iso => (iso < min ? min : iso > max ? max : iso);

export function isIso(value: unknown): value is Iso {
  const m = typeof value === 'string' ? /^(\d{4})-(\d{2})-(\d{2})$/.exec(value) : null;
  return !!m && +m[2] >= 1 && +m[2] <= 12 && +m[3] >= 1 && +m[3] <= daysInMonth(+m[1], +m[2]);
}

export const format = (iso: Iso): string => iso.split('-').reverse().join('/');
export const longDate = (iso: Iso): string => `${WEEKDAYS[weekday(iso)]} ${dayOf(iso)} de ${MONTHS[monthOf(iso) - 1]} de ${yearOf(iso)}`;

/** Lee dd/mm/aaaa. `null` si está incompleta o no existe (31/02/2026). */
export function parse(text: string): Iso | null {
  const m = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(text);
  const iso = m ? `${m[3]}-${m[2]}-${m[1]}` : '';
  return isIso(iso) ? iso : null;
}

/** Pone las barras mientras se escribe. Acepta «5/3/2026» y también una fecha ISO pegada. */
export function mask(raw: string): string {
  if (isIso(raw.trim())) return format(raw.trim());
  const parts = raw.replace(/[^\d/.\-\s]/g, '').split(/[/.\-\s]/);
  const digits = parts.map((part, i) => (i < parts.length - 1 && i < 2 && part.length === 1 ? `0${part}` : part)).join('').slice(0, 8);
  const slash = /[/.\-\s]$/.test(raw);
  if (digits.length > 4 || (digits.length === 4 && slash)) return `${digits.slice(0, 2)}/${digits.slice(2, 4)}/${digits.slice(4)}`;
  if (digits.length > 2 || (digits.length === 2 && slash)) return `${digits.slice(0, 2)}/${digits.slice(2)}`;
  return digits;
}
