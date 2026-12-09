import type { CalendarItem } from '../../interfaces/calendar';

export function isCalendarHoliday(item: CalendarItem): boolean {
  return item.status !== 'Cancelled' && (item.kind === 'NationalHoliday' || item.area === 'festivo');
}
