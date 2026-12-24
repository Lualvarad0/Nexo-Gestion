import { ChangeDetectionStrategy, Component, booleanAttribute, computed, inject, input, output, signal } from '@angular/core';
import { LucideCopy, LucideDynamicIcon, LucideLock, LucidePlus, LucideX } from '@lucide/angular';
import { Toaster } from '../../../shared/toaster';

let next = 0;

/** Interruptor con su explicación. Bloqueado muestra que la regla es fija. */
@Component({
  selector: 'nx-setting-switch',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <div class="rowc">
      <div class="tx"><b [id]="id">{{ label() }}</b>@if (hint()) { <span [id]="id + '-h'">{{ hint() }}</span> }</div>
      @if (fixed()) { <svg class="pin" [lucideIcon]="lock" aria-hidden="true"></svg> }
      <button type="button" class="sw" role="switch" [attr.aria-checked]="on()" [attr.aria-label]="label()" [attr.aria-describedby]="hint() ? id + '-h' : null" [disabled]="fixed()" (click)="changed.emit(!on())"></button>
    </div>
  `,
})
export class SettingSwitch {
  protected readonly id = `ajuste-${next++}`;
  protected readonly lock = LucideLock.icon;
  readonly label = input.required<string>();
  readonly hint = input('');
  readonly on = input.required<boolean>();
  readonly fixed = input(false, { transform: booleanAttribute });
  readonly changed = output<boolean>();
}

export interface Fact { label: string; value: string | null | undefined; tone?: 'ok' | 'warn' }

/** Datos de solo lectura. Lo que no se pudo leer se dice, no se inventa. */
@Component({
  selector: 'nx-setting-facts',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `<dl class="facts">@for (f of facts(); track f.label) { <div><dt>{{ f.label }}</dt><dd [class.none]="!f.value" [class.warn]="f.tone === 'warn'">{{ f.value || 'No disponible en este entorno' }}</dd></div> }</dl>`,
})
export class SettingFacts {
  readonly facts = input.required<readonly Fact[]>();
}

/** Órdenes para copiar. Nexo nunca las ejecuta. */
@Component({
  selector: 'nx-setting-commands',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    @if (title()) { <h3 class="sub">{{ title() }}</h3> }
    <ul class="cmds">
      @for (c of commands(); track c[0]) {
        <li><span>{{ c[0] }}</span><code tabindex="0">{{ c[1] }}</code>
          <button type="button" class="btn s" [attr.aria-label]="'Copiar: ' + c[0]" title="Copiar" (click)="copy(c[1])"><svg [lucideIcon]="icon" aria-hidden="true"></svg></button></li>
      }
    </ul>
    <ng-content />
  `,
})
export class SettingCommands {
  private readonly toaster = inject(Toaster);
  protected readonly icon = LucideCopy.icon;
  readonly title = input('');
  readonly commands = input.required<readonly (readonly [string, string])[]>();

  protected async copy(text: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(text);
      this.toaster.show('Copiado');
    } catch {
      this.toaster.show('No se pudo copiar. Selecciona el texto y cópialo a mano.', 'err');
    }
  }
}

/** Lista corta de textos: se agregan con Enter y se quitan con la ×. */
@Component({
  selector: 'nx-setting-tags',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <span class="lb" [id]="id">{{ label() }}@if (optional()) { <em>· opcional</em> }</span>
    <div class="tags" role="group" [attr.aria-labelledby]="id">
      @for (item of items(); track item) {
        <span class="tag">{{ item }}<button type="button" [attr.aria-label]="'Quitar ' + item" (click)="changed.emit(without(item))"><svg [lucideIcon]="icons.x" aria-hidden="true"></svg></button></span>
      }
      @if (adding()) {
        <input #box type="text" class="add" [attr.aria-label]="add()" [placeholder]="placeholder()" [maxLength]="60"
          (keydown.enter)="$event.preventDefault(); push(box.value); box.value = ''" (keydown.escape)="adding.set(false)" (blur)="push(box.value); adding.set(false)" />
      } @else {
        <button type="button" class="tag new" (click)="open($event)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>{{ add() }}</button>
      }
    </div>
  `,
})
export class SettingTags {
  protected readonly id = `lista-${next++}`;
  protected readonly icons = { x: LucideX.icon, plus: LucidePlus.icon };
  readonly label = input.required<string>();
  readonly add = input('Agregar');
  readonly placeholder = input('');
  readonly optional = input(false, { transform: booleanAttribute });
  readonly items = input.required<readonly string[]>();
  readonly changed = output<string[]>();
  protected readonly adding = signal(false);
  private readonly known = computed(() => new Set(this.items().map((i) => i.toLowerCase())));

  protected open(event: Event): void {
    const group = (event.currentTarget as HTMLElement).parentElement!;
    this.adding.set(true);
    setTimeout(() => group.querySelector('input')?.focus());
  }

  protected without(item: string): string[] { return this.items().filter((i) => i !== item); }

  protected push(text: string): void {
    const value = text.trim();
    if (value && !this.known().has(value.toLowerCase())) this.changed.emit([...this.items(), value]);
  }
}
