import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { LucideDynamicIcon, LucideIconData } from '@lucide/angular';
import { ICONS } from './icons';
import { StatusLook } from './labels';

/** Insignia de estado: texto + ícono + color. */
@Component({
  selector: 'nx-status',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="badge" [class]="'tone-' + look().tone"
    ><svg [lucideIcon]="look().icon" aria-hidden="true"></svg>{{ text() ?? look().label }}</span
  >`,
})
export class StatusBadge {
  readonly look = input.required<StatusLook>();
  readonly text = input<string>();
}

@Component({
  selector: 'nx-page-header',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'mb-5 flex flex-wrap items-end gap-4' },
  template: `
    <div class="min-w-0">
      <h1 class="m-0 flex items-center gap-2.5 text-[26px] leading-tight max-sm:text-[22px]">
        @if (icon(); as i) {
          <span class="grid size-9 place-items-center rounded-[10px] bg-brand-50 text-brand-hover">
            <svg [lucideIcon]="i" class="size-5" aria-hidden="true"></svg>
          </span>
        }
        {{ title() }}
      </h1>
      @if (subtitle()) {
        <p class="muted mt-1 mb-0">{{ subtitle() }}</p>
      }
    </div>
    <div class="ml-auto flex flex-wrap gap-2 max-sm:ml-0 max-sm:w-full"><ng-content /></div>
  `,
})
export class PageHeader {
  readonly title = input.required<string>();
  readonly subtitle = input<string>();
  readonly icon = input<LucideIconData>();
}

@Component({
  selector: 'nx-empty',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  // Sin atributo title: el navegador lo mostraría como una ventanita al pasar el mouse.
  host: { class: 'block px-5 py-10 text-center text-ink-2', '[attr.title]': 'null' },
  template: `
    <div class="mx-auto mb-2.5 grid size-12 place-items-center rounded-xl bg-muted text-ink-3">
      <svg [lucideIcon]="icon()" class="size-5" aria-hidden="true"></svg>
    </div>
    <b class="mb-1 block text-[15px] text-ink">{{ title() }}</b>
    @if (text()) {
      <p class="m-0">{{ text() }}</p>
    }
    <div class="mt-3"><ng-content /></div>
  `,
})
export class EmptyState {
  readonly icon = input<LucideIconData>(ICONS.inbox);
  readonly title = input.required<string>();
  readonly text = input<string>();
}

@Component({
  selector: 'nx-loading',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex items-center justify-center gap-2 py-10 text-ink-2', role: 'status' },
  template: `<svg [lucideIcon]="icons.loader" class="size-5 animate-spin" aria-hidden="true"></svg>{{ text() }}`,
})
export class Loading {
  protected readonly icons = ICONS;
  readonly text = input('Cargando…');
}

/** Error de carga con opción de reintentar. */
@Component({
  selector: 'nx-load-error',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="alert alert-err" role="alert">
    <svg [lucideIcon]="icons.error" aria-hidden="true"></svg>
    <div>{{ message() }}</div>
    <ng-content />
  </div>`,
})
export class LoadError {
  protected readonly icons = ICONS;
  readonly message = input.required<string>();
}

export { Toaster } from './toaster';

/** Indicador para la franja de KPIs. */
@Component({
  selector: 'nx-kpi',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="label"><svg [lucideIcon]="icon()" aria-hidden="true"></svg>{{ label() }}</span>
    <div class="value">{{ value() }}</div>
    @if (hint()) {
      <span class="small muted">{{ hint() }}</span>
    }
  `,
})
export class Kpi {
  readonly label = input.required<string>();
  readonly value = input.required<string | number>();
  readonly icon = input.required<LucideIconData>();
  readonly hint = input<string>();
}

/** Pasos de un flujo (estado de una orden o del asistente de alta). */
@Component({
  selector: 'nx-steps',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<ol class="steps m-0 list-none p-0" aria-label="Progreso">
    @for (name of names(); track name; let i = $index) {
      @if (i > 0) {
        <li class="line" aria-hidden="true"></li>
      }
      <li class="step" [class.on]="i === current()" [class.done]="i < current()" [attr.aria-current]="i === current() ? 'step' : null">
        <span class="n">
          @if (i < current()) {
            <svg [lucideIcon]="icons.check" aria-hidden="true"></svg>
          } @else {
            {{ i + 1 }}
          }
        </span>
        {{ name }}
      </li>
    }
  </ol>`,
})
export class Steps {
  protected readonly icons = ICONS;
  readonly names = input.required<string[]>();
  readonly current = input.required<number>();
  protected readonly total = computed(() => this.names().length);
}
