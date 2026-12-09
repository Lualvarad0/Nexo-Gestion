import { ChangeDetectionStrategy, Component, booleanAttribute, forwardRef, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { LucideDynamicIcon, LucideEye, LucideEyeOff } from '@lucide/angular';

/**
 * Campo de contraseña con botón para mostrarla u ocultarla. Funciona con ngModel:
 * <nx-password-input inputId="password" name="password" autocomplete="current-password" [(ngModel)]="password" />
 */
@Component({
  selector: 'nx-password-input',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => PasswordInput), multi: true }],
  host: { class: 'pwd' },
  styles: `
    :host {
      position: relative;
      display: block;
    }
    .input {
      width: 100%;
      padding-right: 44px;
    }
    .pwd-toggle {
      position: absolute;
      top: 50%;
      right: 4px;
      transform: translateY(-50%);
      display: grid;
      place-items: center;
      width: 36px;
      height: 36px;
      border: 0;
      border-radius: 8px;
      background: transparent;
      color: var(--color-ink-2);
      cursor: pointer;
    }
    .pwd-toggle:hover {
      background: var(--color-muted);
      color: var(--color-ink);
    }
    .pwd-toggle:focus-visible {
      outline: 2px solid var(--color-brand);
      outline-offset: 1px;
    }
    .pwd-toggle svg {
      width: 18px;
      height: 18px;
    }
  `,
  template: `
    <input
      class="input"
      [id]="inputId()"
      [attr.name]="name()"
      [type]="visible() ? 'text' : 'password'"
      [attr.autocomplete]="autocomplete()"
      [attr.aria-describedby]="describedBy()"
      [attr.aria-invalid]="invalid() || null"
      [required]="required()"
      [disabled]="disabled()"
      [value]="value()"
      spellcheck="false"
      autocapitalize="off"
      (input)="onInput($event)"
      (blur)="onTouched()"
    />
    <button
      type="button"
      class="pwd-toggle"
      [attr.aria-label]="visible() ? 'Ocultar contraseña' : 'Mostrar contraseña'"
      [attr.title]="visible() ? 'Ocultar contraseña' : 'Mostrar contraseña'"
      [attr.aria-pressed]="visible()"
      [attr.aria-controls]="inputId()"
      [disabled]="disabled()"
      (click)="visible.set(!visible())"
    >
      <svg [lucideIcon]="visible() ? eyeOff : eye" aria-hidden="true"></svg>
    </button>
  `,
})
export class PasswordInput implements ControlValueAccessor {
  readonly inputId = input.required<string>();
  readonly name = input<string>();
  readonly autocomplete = input('current-password');
  readonly required = input(false, { transform: booleanAttribute });
  readonly invalid = input(false);
  readonly describedBy = input<string | null>(null);

  protected readonly eye = LucideEye.icon;
  protected readonly eyeOff = LucideEyeOff.icon;
  protected readonly visible = signal(false);
  protected readonly value = signal('');
  protected readonly disabled = signal(false);

  private onChange: (value: string) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  writeValue(value: string | null): void {
    this.value.set(value ?? '');
  }

  registerOnChange(fn: (value: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(disabled: boolean): void {
    this.disabled.set(disabled);
  }

  protected onInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.value.set(value);
    this.onChange(value);
  }
}
