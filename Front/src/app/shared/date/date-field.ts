import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, computed, forwardRef, inject, input, output, signal, viewChild } from '@angular/core';
import { NG_VALIDATORS, NG_VALUE_ACCESSOR, type ControlValueAccessor, type ValidationErrors, type Validator } from '@angular/forms';
import { LucideCalendar, LucideDynamicIcon } from '@lucide/angular';
import { format, isIso, mask, parse, today, type Iso } from './date-math';
import { DatePopover } from './date-popover';
import { limitError, limitsOf, shortcutsOf, type DateRule } from './date-rules';

let next = 0;

/**
 * Fecha del sistema: se escribe dd/mm/aaaa o se elige en el calendario. El valor es ISO (aaaa-mm-dd) y, vacío, ''. Reemplaza a
 * `<input type="date">` con `ngModel` o `formControlName`.
 *
 * Una fecha a medias o que no existe vale '' si el campo es obligatorio, así que no se puede guardar. Si es opcional se entrega
 * tal como se escribió y la API la rechaza: nunca se guarda en blanco sin avisar.
 */
@Component({
  selector: 'nx-date-field',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './date-field.css',
  template: `
    <span class="box">
      <input #box type="text" class="input" inputmode="numeric" autocomplete="off" placeholder="dd/mm/aaaa" maxlength="10" [id]="inputId()" [value]="text()" [disabled]="disabled()"
        [attr.aria-label]="label() || null" [attr.aria-required]="required() || null" [attr.aria-invalid]="invalid() || !!error() || null"
        [attr.aria-describedby]="(error() ? errorId + ' ' : '') + (describedby() ?? '') || null" (input)="type()" (blur)="leave()" (keydown)="key($event)" />
      <button #button type="button" [attr.aria-label]="opened() ? 'Cerrar calendario' : 'Abrir calendario'" aria-haspopup="dialog" [attr.aria-expanded]="opened()" [disabled]="disabled()" (click)="toggle(button)"><svg [lucideIcon]="icon" aria-hidden="true"></svg></button>
    </span>
    @if (error(); as message) { <small class="bad" role="alert" [id]="errorId">{{ message }}</small> }
  `,
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => DateField), multi: true },
    { provide: NG_VALIDATORS, useExisting: forwardRef(() => DateField), multi: true },
  ],
})
export class DateField implements ControlValueAccessor, Validator {
  private readonly popover = inject(DatePopover);
  private readonly box = viewChild.required<ElementRef<HTMLInputElement>>('box');
  protected readonly icon = LucideCalendar.icon;
  protected readonly errorId = `fecha-error-${next++}`;

  readonly rule = input.required<DateRule>();
  /** Límite más estrecho que el del tipo de fecha. */
  readonly min = input<Iso | null>();
  readonly max = input<Iso | null>();
  readonly inputId = input<string>(`fecha-${next}`);
  readonly label = input<string>();
  readonly describedby = input<string>();
  readonly required = input(false, { transform: (v: unknown) => v !== false && v != null });
  /** Error que marca la pantalla (por ejemplo, el que devolvió la API). */
  readonly invalid = input(false);

  /** La persona escribió o eligió otra fecha (no se emite cuando la pantalla cambia el valor). */
  readonly edited = output<string>();

  protected readonly text = signal('');
  protected readonly disabled = signal(false);
  protected readonly opened = signal(false);
  private readonly left = signal(true);
  /** Fecha con la que se abrió el campo: aunque hoy esté fuera de los límites, no obliga a cambiarla. */
  private readonly stored = signal<Iso | null>(null);
  private readonly now = signal(today());
  private readonly limits = computed(() => {
    const { min, max } = limitsOf(this.rule(), this.now());
    const [low, high] = [this.min(), this.max()];
    return { min: low && low > min ? low : min, max: high && high < max ? high : max };
  });
  private readonly problem = computed(() => {
    const text = this.text();
    if (!text) return null;
    const date = parse(text);
    if (!date) return text.length === 10 ? 'Esa fecha no existe' : 'Escribe la fecha completa: dd/mm/aaaa';
    return date === this.stored() ? null : limitError(date, this.limits(), this.now());
  });
  /** Mientras se escribe no se marca lo que aún está a medias. */
  protected readonly error = computed(() => (this.left() || this.text().length === 10 ? this.problem() : null));

  private changed: (value: string) => void = () => undefined;
  private touched: () => void = () => undefined;
  private sent = '';
  private close: () => void = () => undefined;

  constructor() { inject(DestroyRef).onDestroy(() => this.close()); }

  writeValue(value: unknown): void {
    const date = typeof value === 'string' && isIso(value.slice(0, 10)) ? value.slice(0, 10) : null;
    this.stored.set(date);
    this.sent = date ?? '';
    this.text.set(date ? format(date) : '');
    this.left.set(true);
  }

  registerOnChange(fn: (value: string) => void): void { this.changed = fn; }
  registerOnTouched(fn: () => void): void { this.touched = fn; }
  setDisabledState(disabled: boolean): void { this.disabled.set(disabled); }
  validate(): ValidationErrors | null { const problem = this.problem(); return problem ? { fecha: problem } : null; }

  protected type(): void {
    const box = this.box().nativeElement;
    const atEnd = (box.selectionStart ?? 0) >= box.value.length;
    // Al borrar una barra se borra también el número anterior; si no, la barra volvería a aparecer.
    const erasing = box.value.length < this.text().length && this.text().startsWith(box.value);
    const digits = box.value.slice(0, box.selectionStart ?? 0).replace(/\D/g, '').length;
    const text = erasing && atEnd ? box.value.replace(/\/$/, '') : mask(box.value);
    this.left.set(false);
    this.text.set(text);
    box.value = text;
    if (!atEnd) { let at = 0; for (let seen = 0; at < text.length && seen < digits; at++) if (/\d/.test(text[at])) seen++; box.setSelectionRange(at, at); }
    this.now.set(today());
    this.send(parse(text) ?? '');
  }

  private send(value: string): void {
    if (value === this.sent) return;
    this.sent = value;
    this.changed(value);
    this.edited.emit(value);
  }

  protected leave(): void {
    this.left.set(true);
    if (this.text() && !parse(this.text()) && !this.required()) this.send(this.text());
    this.touched();
  }

  protected key(event: KeyboardEvent): void {
    if (event.key === 'Escape' && this.opened()) {
      event.stopPropagation();
      this.close();
      return;
    }
    if (event.key !== 'ArrowDown' || !event.altKey) return;
    event.preventDefault();
    this.open(this.box().nativeElement);
  }

  protected toggle(button: HTMLElement): void { if (this.opened()) this.close(); else this.open(button); }

  private open(origin: HTMLElement): void {
    if (this.disabled()) return;
    this.now.set(today());
    const date = parse(this.text());
    this.opened.set(true);
    this.close = this.popover.open({
      origin, limits: this.limits(), today: this.now(), value: date ? { from: date, to: date } : null, shortcuts: shortcutsOf(this.rule(), this.now()),
      startInYears: this.rule() === 'nacimiento', clearable: !this.required() && !!this.text(), closed: () => this.opened.set(false),
      done: (value) => {
        this.text.set(value ? format(value.from) : '');
        this.left.set(true);
        this.send(value?.from ?? '');
        this.touched();
      },
    });
  }
}
