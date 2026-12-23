import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, computed, inject, input, model, signal, viewChild } from '@angular/core';
import { LucideCalendarRange, LucideDynamicIcon } from '@lucide/angular';
import { format, isIso, spanDays, today, type Iso } from './date-math';
import { DatePopover } from './date-popover';
import { limitsOf, type DateRule } from './date-rules';

/** Rango de fechas para filtros y reportes. `from` y `to` son ISO; los dos vacíos significan «todas las fechas». */
@Component({
  selector: 'nx-date-range',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host{display:inline-block;min-width:0;max-width:100%}
    button{font:inherit;font-size:13px;width:100%;min-height:36px;display:flex;align-items:center;gap:8px;border:1px solid #e6e9f0;background:#fff;color:#141a2b;border-radius:9px;padding:6px 10px;cursor:pointer;font-variant-numeric:tabular-nums;text-align:left}
    button:hover{background:#fafbfd}button:focus-visible{outline:2px solid #2563eb;outline-offset:2px}
    svg{width:16px;height:16px;color:#5d6680;flex:none}.days{color:#5d6680;font-size:12px;white-space:nowrap}
    @media (max-width:900px){button{min-height:42px}}
  `,
  template: `
    <button #box type="button" [id]="inputId()" aria-haspopup="dialog" [attr.aria-expanded]="opened()" [attr.aria-label]="label() + ': ' + text()" (click)="toggle()"><svg [lucideIcon]="icon" aria-hidden="true"></svg><span>{{ text() }}</span>
      @if (days(); as n) { <span class="days">· {{ n }} {{ n === 1 ? 'día' : 'días' }}</span> }</button>
  `,
})
export class DateRangeField {
  private readonly popover = inject(DatePopover);
  private readonly box = viewChild.required<ElementRef<HTMLButtonElement>>('box');
  protected readonly icon = LucideCalendarRange.icon;
  readonly from = model<Iso>('');
  readonly to = model<Iso>('');
  readonly rule = input<DateRule>('reporte');
  readonly label = input('Fechas');
  readonly inputId = input<string>();
  readonly placeholder = input('Todas las fechas');
  protected readonly opened = signal(false);
  private readonly value = computed(() => (isIso(this.from()) && isIso(this.to()) ? { from: this.from(), to: this.to() } : null));
  protected readonly text = computed(() => { const v = this.value(); return !v ? this.placeholder() : v.from === v.to ? format(v.from) : `${format(v.from)} – ${format(v.to)}`; });
  protected readonly days = computed(() => { const v = this.value(); return v ? spanDays(v.from, v.to) : 0; });
  private close: () => void = () => undefined;

  constructor() { inject(DestroyRef).onDestroy(() => this.close()); }

  protected toggle(): void {
    if (this.opened()) return this.close();
    const now = today();
    this.opened.set(true);
    this.close = this.popover.open({
      origin: this.box().nativeElement, range: true, limits: limitsOf(this.rule(), now), today: now, value: this.value(), clearable: !!this.value(),
      closed: () => this.opened.set(false), done: (value) => { this.from.set(value?.from ?? ''); this.to.set(value?.to ?? ''); },
    });
  }
}
