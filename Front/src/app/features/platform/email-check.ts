import { ChangeDetectionStrategy, Component, input, signal } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ICONS } from '../../shared/icons';
import { PlatformApi } from '../../api/platform';

/** Formato estricto, igual al que valida la API (EmailRules.IsWellFormed). */
export const STRICT_EMAIL =
  /^[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+(\.[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+)*@([A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63}$/;

export function isWellFormedEmail(email: string): boolean {
  const value = email.trim();
  const at = value.indexOf('@');
  return value.length <= 254 && at > 0 && at <= 64 && STRICT_EMAIL.test(value);
}

const COMMON_DOMAINS = ['gmail.com', 'hotmail.com', 'outlook.com', 'yahoo.com', 'icloud.com', 'live.com', 'outlook.es', 'yahoo.es', 'hotmail.es'];

/** Sugiere el dominio común más parecido cuando hay un error de tipeo (p. ej. «gmial.com» → «gmail.com»). */
export function suggestEmail(email: string): string | null {
  const [local, domain] = email.trim().toLowerCase().split('@');
  if (!local || !domain || COMMON_DOMAINS.includes(domain)) return null;
  let best: string | null = null;
  let bestDistance = 3;
  for (const candidate of COMMON_DOMAINS) {
    const d = distance(domain, candidate);
    if (d > 0 && d < bestDistance) {
      best = candidate;
      bestDistance = d;
    }
  }
  return best ? `${local}@${best}` : null;
}

function distance(a: string, b: string): number {
  const row = Array.from({ length: b.length + 1 }, (_, i) => i);
  for (let i = 1; i <= a.length; i++) {
    let prev = row[0];
    row[0] = i;
    for (let j = 1; j <= b.length; j++) {
      const tmp = row[j];
      row[j] = Math.min(row[j] + 1, row[j - 1] + 1, prev + (a[i - 1] === b[j - 1] ? 0 : 1));
      prev = tmp;
    }
  }
  return row[b.length];
}

export type EmailState =
  | { kind: 'idle' }
  | { kind: 'checking'; email: string }
  | { kind: 'ok'; email: string }
  | { kind: 'error'; email: string; message: string; suggestion: string | null };

/**
 * Verificación de un campo de correo: formato estricto en el navegador y, para un correo bien escrito,
 * consulta a la API que el dominio exista y reciba correo (registros MX).
 */
export class EmailVerification {
  readonly state = signal<EmailState>({ kind: 'idle' });

  constructor(private readonly api: PlatformApi) {}

  /** Comprueba el correo. Devuelve true si es válido; reutiliza el último resultado si no cambió. */
  async check(raw: string): Promise<boolean> {
    const email = raw.trim();
    const current = this.state();
    if (current.kind !== 'idle' && current.kind !== 'checking' && current.email === email) return current.kind === 'ok';
    if (!isWellFormedEmail(email)) {
      this.state.set({ kind: 'error', email, message: 'El correo no tiene un formato válido.', suggestion: suggestEmail(email) });
      return false;
    }
    this.state.set({ kind: 'checking', email });
    try {
      const result = await firstValueFrom(this.api.emailCheck(email));
      if (this.state().kind !== 'checking') return result.valid;
      this.state.set(
        result.valid
          ? { kind: 'ok', email }
          : { kind: 'error', email, message: result.message ?? 'No pudimos verificar el correo.', suggestion: suggestEmail(email) },
      );
      return result.valid;
    } catch {
      // Sin respuesta de la API: la validación definitiva la hace el servidor al guardar.
      this.state.set({ kind: 'idle' });
      return true;
    }
  }

  reset(): void {
    this.state.set({ kind: 'idle' });
  }
}

/** Mensaje bajo el campo de correo con el resultado de la verificación. */
@Component({
  selector: 'nx-email-hint',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    @let s = state();
    @switch (s.kind) {
      @case ('checking') {
        <span class="small muted flex items-center gap-1.5" role="status">
          <svg [lucideIcon]="icons.loader" class="size-3.5 animate-spin" aria-hidden="true"></svg>Verificando el dominio del correo…
        </span>
      }
      @case ('ok') {
        <span class="small flex items-center gap-1.5 text-ok" role="status">
          <svg [lucideIcon]="icons.ok" class="size-3.5" aria-hidden="true"></svg>El dominio existe y recibe correos.
        </span>
      }
      @case ('error') {
        <span class="field-error" [id]="errorId()">
          <svg [lucideIcon]="icons.error" aria-hidden="true"></svg>
          <span>
            {{ s.message }}
            @if (s.suggestion) {
              ¿Quisiste decir <button type="button" class="link-btn" (click)="accept()(s.suggestion)">{{ s.suggestion }}</button>?
            }
          </span>
        </span>
      }
    }
  `,
  styles: `
    .link-btn {
      all: unset;
      cursor: pointer;
      font-weight: 600;
      text-decoration: underline;
    }
    .link-btn:focus-visible {
      outline: 2px solid var(--color-brand);
    }
  `,
})
export class EmailHint {
  protected readonly icons = ICONS;
  readonly state = input.required<EmailState>();
  readonly errorId = input<string>();
  readonly accept = input<(suggestion: string) => void>(() => undefined);
}
