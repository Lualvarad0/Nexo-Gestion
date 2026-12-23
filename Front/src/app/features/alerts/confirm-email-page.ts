import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { Api, type ApiError } from '../../api/core';
import { ICONS } from '../../shared/icons';
import { ActivationShell } from '../activation/activation-shell';

/** Confirma el correo de avisos con un clic: así un lector de enlaces del buzón no lo confirma por la persona. */
@Component({
  selector: 'nx-confirm-email-page',
  imports: [ActivationShell, LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../activation/activation-form.css',
  template: `
    <nx-activation-shell>
      <div class="frm" aria-live="polite">
        @if (email()) {
          <span class="state-icon done"><svg [lucideIcon]="icons.check" aria-hidden="true"></svg></span>
          <h1>Correo confirmado</h1>
          <p class="lead">Desde ahora los avisos llegarán a {{ email() }}.</p>
          <div class="actions"><a class="btn btn-primary" routerLink="/app">Ir a Nexo</a></div>
        } @else if (error()) {
          <span class="state-icon"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg></span>
          <h1>No pudimos confirmarlo</h1>
          <p class="lead">{{ error() }}</p>
          <div class="actions"><a class="btn btn-primary" routerLink="/app/perfil/notificaciones">Ir a Notificaciones</a></div>
        } @else {
          <span class="state-icon done"><svg [lucideIcon]="icons.mail" aria-hidden="true"></svg></span>
          <h1>Confirma este correo</h1>
          <p class="lead">Recibirás aquí los avisos de Nexo Gestión. Tu correo para ingresar no cambia.</p>
          <div class="actions"><button class="btn btn-primary" type="button" [disabled]="busy()" (click)="confirm()">{{ busy() ? 'Confirmando…' : 'Confirmar correo' }}</button></div>
        }
      </div>
    </nx-activation-shell>
  `,
})
export class ConfirmEmailPage {
  private readonly api = inject(Api);
  protected readonly icons = ICONS;
  readonly token = input.required<string>();
  protected readonly busy = signal(false);
  protected readonly email = signal('');
  protected readonly error = signal('');

  protected async confirm(): Promise<void> {
    this.busy.set(true);
    try {
      this.email.set((await firstValueFrom(this.api.post<{ email: string }>('/auth/alert-email/confirm', { token: this.token() }))).email);
    } catch (e) {
      this.error.set((e as ApiError).message);
    } finally {
      this.busy.set(false);
    }
  }
}
