import { A11yModule } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, input, linkedSignal, output, viewChildren } from '@angular/core';
import { LucideChevronDown, LucideChevronLeft, LucideChevronRight, LucideDynamicIcon } from '@lucide/angular';
import { MONTHS, addDays, addMonths, build, clamp, endOfMonth, format, monthOf, spanDays, startOfMonth, yearOf, type Iso } from './date-math';
import { rangeShortcuts, type DateLimits, type DateShortcut } from './date-rules';
import { MonthGrid } from './month-grid';

/** Calendario del selector: una fecha o un rango. Se abre sobre la página o, en pantallas angostas, como hoja desde abajo. */
@Component({
  selector: 'nx-date-panel',
  imports: [A11yModule, LucideDynamicIcon, MonthGrid],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.range]': 'range()', '[class.sheet]': 'sheet()' },
  styleUrl: './date-panel.css',
  template: `
    <div class="pop" role="dialog" tabindex="-1" aria-modal="true" [attr.aria-label]="range() ? 'Elegir un rango de fechas' : 'Elegir una fecha'" cdkTrapFocus>
      @if (sheet()) { <span class="grab" aria-hidden="true"></span> }
      @if (mode() === 'years') {
        <div class="ph"><button type="button" class="tt" (click)="show('days')"><svg [lucideIcon]="icons.left" aria-hidden="true"></svg>Elige el año</button></div>
        <div class="yg">@for (y of years(); track y) { <button type="button" [class.sel]="y === year()" [class.cur]="y === thisYear()" [attr.aria-pressed]="y === year()" (click)="pickYear(y)">{{ y }}</button> }</div>
      } @else if (mode() === 'months') {
        <div class="ph"><button type="button" class="tt" (click)="show('years')"><svg [lucideIcon]="icons.left" aria-hidden="true"></svg>{{ year() }}</button></div>
        <div class="mg">@for (m of months(); track m.date) { <button type="button" [class.sel]="m.date === month()" [attr.aria-label]="m.name" [attr.aria-pressed]="m.date === month()" [disabled]="m.disabled" (click)="pickMonth(m.date)">{{ m.name.slice(0, 3) }}</button> }</div>
      } @else {
        <div class="body">
          @if (range()) {
            <div class="pre">@for (s of ranges(); track s.label) { <button type="button" [class.on]="s.from === from() && s.to === to()" [attr.aria-pressed]="s.from === from() && s.to === to()" (click)="preset(s.from, s.to)">{{ s.label }}</button> }</div>
          }
          <div>
            <div class="ph">
              <button type="button" class="nv" aria-label="Mes anterior" [disabled]="!canGo(-1)" (click)="go(-1)"><svg [lucideIcon]="icons.left" aria-hidden="true"></svg></button>
              <span class="t"><button type="button" [attr.aria-label]="'Elegir mes, ' + monthName()" (click)="show('months')">{{ monthName() }}<svg [lucideIcon]="icons.down" aria-hidden="true"></svg></button>
                <button type="button" [attr.aria-label]="'Elegir año, ' + year()" (click)="show('years')">{{ year() }}<svg [lucideIcon]="icons.down" aria-hidden="true"></svg></button></span>
              @if (!two()) { <button type="button" class="nv" aria-label="Mes siguiente" [disabled]="!canGo(1)" (click)="go(1)"><svg [lucideIcon]="icons.right" aria-hidden="true"></svg></button> }
            </div>
            <nx-month-grid [month]="month()" [limits]="limits()" [today]="today()" [from]="from()" [to]="to()" [focused]="tabStop()" [onlyMonth]="two()" (picked)="pick($event)" (moved)="focus($event)" />
          </div>
          @if (two()) {
            <div>
              <div class="ph"><span class="t still">{{ nextName() }}</span><button type="button" class="nv" aria-label="Mes siguiente" [disabled]="!canGo(1)" (click)="go(1)"><svg [lucideIcon]="icons.right" aria-hidden="true"></svg></button></div>
              <nx-month-grid [month]="next()" [limits]="limits()" [today]="today()" [from]="from()" [to]="to()" [focused]="tabStop()" [onlyMonth]="true" (picked)="pick($event)" (moved)="focus($event)" />
            </div>
          }
        </div>
      }
      @if (range()) {
        <div class="rf"><span aria-live="polite">{{ from() ? short(from()!) : '—' }} → {{ to() ? short(to()!) : 'elige el fin' }}@if (from() && to()) { · <b>{{ span() }} {{ span() === 1 ? 'día' : 'días' }}</b> }</span>
          <span class="acts">@if (clearable()) { <button type="button" class="clr" (click)="cleared.emit()">Borrar</button> }
            <button type="button" class="btn" (click)="closed.emit()">Cancelar</button><button type="button" class="btn p" [disabled]="!from() || !to()" (click)="applied.emit({ from: from()!, to: to()! })">Aplicar</button></span></div>
      } @else if (mode() === 'days' && (usable().length || clearable())) {
        <div class="pf">@for (s of usable(); track s.label) { <button type="button" (click)="applied.emit({ from: s.date, to: s.date })">{{ s.label }}</button> }
          @if (clearable()) { <button type="button" class="clr" (click)="cleared.emit()">Borrar</button> }</div>
      }
    </div>
  `,
})
export class DatePanel {
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly grids = viewChildren(MonthGrid);
  protected readonly icons = { left: LucideChevronLeft.icon, right: LucideChevronRight.icon, down: LucideChevronDown.icon };

  readonly limits = input.required<DateLimits>();
  readonly today = input.required<Iso>();
  readonly value = input<{ from: Iso; to: Iso } | null>(null);
  readonly range = input(false);
  readonly sheet = input(false);
  readonly clearable = input(false);
  readonly shortcuts = input<DateShortcut[]>([]);
  /** Nacimiento: empieza por el año para no pasar mes por mes. */
  readonly startInYears = input(false);
  readonly applied = output<{ from: Iso; to: Iso }>();
  readonly cleared = output<void>();
  readonly closed = output<void>();

  protected readonly from = linkedSignal<Iso | null>(() => this.value()?.from ?? null);
  protected readonly to = linkedSignal<Iso | null>(() => this.value()?.to ?? null);
  protected readonly mode = linkedSignal<'days' | 'months' | 'years'>(() => (this.startInYears() && !this.value() ? 'years' : 'days'));
  protected readonly two = computed(() => this.range() && !this.sheet());

  /** Día que tiene (o recibiría) el foco: lo elegido o, si no hay nada, hoy dentro de los límites. */
  private readonly active = linkedSignal<Iso>(() => clamp(this.value()?.to ?? this.today(), this.limits().min, this.limits().max));
  protected readonly month = linkedSignal<Iso>(() => {
    const month = startOfMonth(clamp(this.value()?.to ?? this.today(), this.limits().min, this.limits().max));
    return this.two() && addMonths(month, -1) >= startOfMonth(this.limits().min) ? addMonths(month, -1) : month;
  });
  protected readonly next = computed(() => addMonths(this.month(), 1));
  protected readonly year = computed(() => yearOf(this.month()));
  protected readonly thisYear = computed(() => yearOf(this.today()));
  protected readonly monthName = computed(() => MONTHS[monthOf(this.month()) - 1]);
  protected readonly nextName = computed(() => `${MONTHS[monthOf(this.next()) - 1]} ${yearOf(this.next())}`);
  private readonly lastShown = computed(() => (this.two() ? this.next() : this.month()));
  /** Si el día activo no está a la vista, el tabulador llega al primer día disponible del mes. */
  protected readonly tabStop = computed(() => {
    const day = this.active();
    return day >= this.month() && day <= endOfMonth(this.lastShown()) ? day : clamp(this.month(), this.limits().min, this.limits().max);
  });

  /** Del límite superior hacia abajo: nunca aparece un año que no se puede elegir. */
  protected readonly years = computed(() => {
    const [min, max] = [yearOf(this.limits().min), yearOf(this.limits().max)];
    return Array.from({ length: max - min + 1 }, (_, i) => max - i);
  });
  protected readonly months = computed(() => MONTHS.map((name, i) => {
    const date = build(this.year(), i + 1, 1);
    return { name, date, disabled: endOfMonth(date) < this.limits().min || date > this.limits().max };
  }));
  protected readonly usable = computed(() => this.shortcuts().filter((s) => s.date >= this.limits().min && s.date <= this.limits().max));
  protected readonly ranges = computed(() => {
    const { min, max } = this.limits();
    return rangeShortcuts(this.today()).filter((s) => s.to >= min && s.from <= max).map((s) => ({ ...s, from: clamp(s.from, min, max), to: clamp(s.to, min, max) }));
  });
  protected readonly span = computed(() => spanDays(this.from()!, this.to()!));
  protected readonly short = format;

  /** Al abrir, el foco va al día elegido (o a hoy); en la cuadrícula de años, al año. */
  focusStart(): void {
    afterNextRender(() => { if (this.mode() === 'days') this.focusDay(); else this.focusGrid(); }, { injector: this.injector });
  }

  protected canGo(step: number): boolean {
    return step < 0 ? addDays(this.month(), -1) >= this.limits().min : addMonths(this.lastShown(), 1) <= this.limits().max;
  }

  protected go(step: number): void { this.month.update((m) => addMonths(m, step)); }

  protected show(mode: 'days' | 'months' | 'years'): void {
    this.mode.set(mode);
    if (mode === 'days') this.focusStart(); else afterNextRender(() => this.focusGrid(), { injector: this.injector });
  }

  protected pickYear(year: number): void {
    this.setMonth(build(year, monthOf(this.month()), 1));
    this.show(this.startInYears() ? 'months' : 'days');
  }

  protected pickMonth(month: Iso): void {
    this.setMonth(month);
    this.show('days');
  }

  /** Con dos meses a la vista, el segundo tampoco pasa del límite. */
  private setMonth(month: Iso): void {
    const { min, max } = this.limits();
    const last = this.two() ? addMonths(startOfMonth(max), -1) : startOfMonth(max);
    this.month.set(clamp(month, startOfMonth(min), last < startOfMonth(min) ? startOfMonth(min) : last));
  }

  protected pick(date: Iso): void {
    if (!this.range()) return this.applied.emit({ from: date, to: date });
    this.active.set(date);
    const from = this.from();
    if (!from || this.to()) { this.from.set(date); this.to.set(null); }
    else if (date < from) { this.from.set(date); this.to.set(from); }
    else this.to.set(date);
  }

  protected preset(from: Iso, to: Iso): void {
    this.from.set(from);
    this.to.set(to);
    this.active.set(to);
    this.setMonth(this.two() ? addMonths(startOfMonth(to), -1) : startOfMonth(to));
  }

  /** Mueve el foco con las flechas y cambia de mes si hace falta. */
  protected focus(date: Iso): void {
    this.active.set(date);
    if (date < this.month()) this.month.set(startOfMonth(date));
    else if (date > endOfMonth(this.lastShown())) this.month.set(this.two() ? addMonths(startOfMonth(date), -1) : startOfMonth(date));
    afterNextRender(() => this.focusDay(), { injector: this.injector });
  }

  private focusDay(): void { this.grids().some((grid) => grid.focus(this.tabStop())); }
  private focusGrid(): void { (this.host.nativeElement.querySelector<HTMLElement>('.yg .sel,.mg .sel') ?? this.host.nativeElement.querySelector<HTMLElement>('.yg button,.mg button'))?.focus(); }
}
