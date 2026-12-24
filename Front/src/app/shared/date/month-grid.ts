import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, output } from '@angular/core';
import { WEEKDAYS, addDays, addMonths, clamp, dayOf, longDate, startOfMonth, weekday, type Iso } from './date-math';
import type { DateLimits } from './date-rules';
import { holidayName } from './holidays';

/** Días de un mes, de lunes a domingo. Un solo día recibe el foco y las flechas lo mueven. */
@Component({
  selector: 'nx-month-grid',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(keydown)': 'key($event)', '(focusin)': 'next = null' },
  styleUrl: './month-grid.css',
  template: `
    <div class="wk" aria-hidden="true">@for (name of weekdays; track name) { <span>{{ name.slice(0, 2) }}</span> }</div>
    <div class="days">
      @for (d of days(); track d.date) {
        <button type="button" [attr.data-date]="d.date" [class]="d.style" [disabled]="d.disabled" [tabindex]="d.date === focused() ? 0 : -1" [attr.aria-label]="d.label"
          [attr.aria-current]="d.date === today() ? 'date' : null" [attr.aria-pressed]="d.selected" [title]="d.holiday" (click)="picked.emit(d.date)">{{ d.number }}</button>
      }
    </div>
  `,
})
export class MonthGrid {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** Primer día del mes que se muestra. */
  readonly month = input.required<Iso>();
  readonly limits = input.required<DateLimits>();
  readonly today = input.required<Iso>();
  readonly from = input<Iso | null>(null);
  /** Fin del rango; sin rango es igual a `from`. */
  readonly to = input<Iso | null>(null);
  /** Día al que se llega con el tabulador. */
  readonly focused = input<Iso | null>(null);
  /** Con dos meses a la vista no se repiten los días de los meses vecinos. */
  readonly onlyMonth = input(false);
  readonly picked = output<Iso>();
  readonly moved = output<Iso>();
  protected readonly weekdays = WEEKDAYS;
  /** Día al que ya se movió con el teclado mientras el foco todavía no llega: sin esto, flecha y Enter seguidos eligen el día anterior. */
  protected next: Iso | null = null;

  protected readonly days = computed(() => {
    const [month, { min, max }, from, to, now, only] = [this.month(), this.limits(), this.from(), this.to(), this.today(), this.onlyMonth()];
    const first = addDays(month, -weekday(month));
    return Array.from({ length: 42 }, (_, i) => {
      const date = addDays(first, i);
      const outside = startOfMonth(date) !== month;
      const holiday = holidayName(date) ?? '';
      const selected = date === from || date === to;
      const style = [
        outside && (only ? 'gone' : 'o'), date === now && 'td', holiday && 'hol', selected && 'sel', from && to && date > from && date < to && 'in',
        from && to && from !== to && (date === from ? 'rs' : date === to && 're'),
      ].filter(Boolean).join(' ');
      return { date, number: dayOf(date), style, holiday, selected, disabled: date < min || date > max, label: longDate(date) + (holiday ? `, feriado: ${holiday}` : '') };
    });
  });

  focus(date: Iso): boolean {
    const button = this.host.nativeElement.querySelector<HTMLButtonElement>(`button[data-date="${date}"]:not(.gone)`);
    button?.focus();
    return !!button;
  }

  protected key(event: KeyboardEvent): void {
    const date = this.next ?? (event.target as HTMLElement).dataset['date'];
    if (!date || event.altKey || event.ctrlKey || event.metaKey) return;
    if (event.key === 'Enter' && this.next) {
      event.preventDefault();
      this.next = null;
      this.picked.emit(date);
      return;
    }
    const steps: Record<string, () => Iso> = {
      ArrowLeft: () => addDays(date, -1), ArrowRight: () => addDays(date, 1), ArrowUp: () => addDays(date, -7), ArrowDown: () => addDays(date, 7),
      Home: () => addDays(date, -weekday(date)), End: () => addDays(date, 6 - weekday(date)),
      PageUp: () => addMonths(date, event.shiftKey ? -12 : -1), PageDown: () => addMonths(date, event.shiftKey ? 12 : 1),
    };
    const to = steps[event.key]?.();
    if (!to) return;
    event.preventDefault();
    this.next = clamp(to, this.limits().min, this.limits().max);
    this.moved.emit(this.next);
  }
}
