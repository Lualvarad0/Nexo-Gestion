import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthApi } from '../../api/auth';
import { ApiError } from '../../api/core';
import type { ActivationState } from '../../interfaces/auth';
import { ICONS } from '../../shared/icons';

const TEXTS: Record<Exclude<ActivationState, 'Valid'>, { title: string; text: string }> = {
  Expired: { title: 'Este enlace ya venció', text: 'Por seguridad, los enlaces de activación duran 7 días. Pide uno nuevo y te llegará por correo.' },
  Used: { title: 'Este enlace ya se usó', text: 'Cada enlace sirve una sola vez. Si ya activaste tu cuenta, entra con tu correo y tu contraseña.' },
  Replaced: { title: 'Este enlace ya no sirve', text: 'Es posible que te hayamos enviado uno más reciente: busca el último correo de Nexo Gestión. Si no lo encuentras, pide otro.' },
  Invalid: { title: 'No reconocemos este enlace', text: 'Revisa que esté completo o ábrelo directamente desde el correo. Si sigue sin funcionar, pide uno nuevo.' },
};

/** Enlace que no se puede usar. No dice si hay una invitación o una cuenta detrás. */
@Component({
  selector: 'nx-activation-link-state',
  imports: [FormsModule, LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './activation-form.css',
  template: `
    <form class="frm" (ngSubmit)="request()">
      @if (sent()) {
        <span class="state-icon done"><svg [lucideIcon]="icons.mail" aria-hidden="true"></svg></span>
        <div class="heading" role="status">
          <h1>Recibimos tu solicitud</h1>
          <p class="lead">Si hay una invitación pendiente a tu nombre, avisamos a quien la administra para que te envíe un enlace nuevo. Llegará a tu correo.</p>
        </div>
        <p class="lead">¿Es urgente? Escribe a <a [href]="'mailto:' + support()">{{ support() }}</a>.</p>
      } @else {
        <span class="state-icon"><svg [lucideIcon]="state() === 'Expired' ? icons.clock : icons.warning" aria-hidden="true"></svg></span>
        <div class="heading">
          <h1>{{ text().title }}</h1>
          <p class="lead">{{ text().text }}</p>
        </div>
        @if (state() === 'Invalid') {
          <div class="field">
            <label for="link-email">Correo donde recibiste la invitación</label>
            <span class="with-icon"><svg [lucideIcon]="icons.mail" aria-hidden="true"></svg>
              <input id="link-email" class="input" type="email" name="email" autocomplete="email" required [(ngModel)]="email" /></span>
          </div>
        }
        @if (error()) { <p class="field-error m-0" role="alert">{{ error() }}</p> }
        <div class="actions">
          @if (state() === 'Used') { <a class="btn btn-primary" routerLink="/ingresar">Ir a ingresar</a> }
          <button class="btn" [class.btn-primary]="state() !== 'Used'" [class.btn-secondary]="state() === 'Used'" type="submit"
            [disabled]="busy() || (state() === 'Invalid' && !email().trim())">{{ busy() ? 'Enviando…' : 'Pedir un enlace nuevo' }}</button>
          @if (state() !== 'Used') { <a class="btn btn-ghost" routerLink="/ingresar">Ya tengo cuenta</a> }
        </div>
      }
    </form>
  `,
})
export class ActivationLinkState {
  private readonly api = inject(AuthApi);
  protected readonly icons = ICONS;
  readonly state = input.required<Exclude<ActivationState, 'Valid'>>();
  readonly token = input.required<string>();
  readonly support = input.required<string>();

  protected readonly text = computed(() => TEXTS[this.state()]);
  protected readonly email = signal('');
  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly error = signal('');

  protected async request(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.api.requestActivationLink(this.token(), this.email().trim() || null));
      this.sent.set(true);
    } catch (error) {
      this.error.set((error as ApiError).message);
    } finally {
      this.busy.set(false);
    }
  }
}
