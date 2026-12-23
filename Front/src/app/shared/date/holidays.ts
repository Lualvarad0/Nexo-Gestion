import { addDays, build, weekday, type Iso } from './date-math';

const cache = new Map<number, Map<Iso, string>>();

/** Domingo de Pascua (Meeus/Jones/Butcher). */
function easter(year: number): Iso {
  const [a, b, c] = [year % 19, Math.floor(year / 100), year % 100];
  const [d, e, f] = [Math.floor(b / 4), b % 4, Math.floor((b + 8) / 25)];
  const g = Math.floor((b - f + 1) / 3);
  const h = (19 * a + b - d - g + 15) % 30;
  const [i, k] = [Math.floor(c / 4), c % 4];
  const l = (32 + 2 * e + 2 * i - h - k) % 7;
  const m = Math.floor((a + 11 * h + 22 * l) / 451);
  return build(year, Math.floor((h + l - 7 * m + 114) / 31), ((h + l - 7 * m + 114) % 31) + 1);
}

/** Martes → lunes; miércoles y jueves → viernes; sábado → viernes; domingo → lunes. */
const MOVE = [0, -1, 2, 1, 0, -1, 1];

/** Feriados nacionales de Ecuador con sus traslados: la misma regla que `EcuadorHolidays` en la API. */
function holidaysOf(year: number): Map<Iso, string> {
  const known = cache.get(year);
  if (known) return known;
  const sunday = easter(year);
  const days = new Map<Iso, string>([
    [build(year, 1, 1), 'Año Nuevo'], [addDays(sunday, -48), 'Carnaval'], [addDays(sunday, -47), 'Carnaval'], [addDays(sunday, -2), 'Viernes Santo'],
    [build(year, 12, 25), 'Navidad'],
  ]);
  const movable: [number, number, string][] = [
    [5, 1, 'Día del Trabajo'], [5, 24, 'Batalla de Pichincha'], [8, 10, 'Primer Grito de Independencia'], [10, 9, 'Independencia de Guayaquil'],
    [11, 2, 'Día de los Difuntos'], [11, 3, 'Independencia de Cuenca'],
  ];
  for (const [month, day, name] of movable) {
    const original = build(year, month, day);
    const moved = addDays(original, MOVE[weekday(original)]);
    days.set(days.has(moved) ? original : moved, name);
  }
  cache.set(year, days);
  return days;
}

export const holidayName = (iso: Iso): string | undefined => holidaysOf(Number(iso.slice(0, 4))).get(iso);
