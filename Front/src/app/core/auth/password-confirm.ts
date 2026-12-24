import { Dialog, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, Injectable, Injector, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { Api, type ApiError } from '../../api/core';
import { Modal } from '../../shared/modal';
import { PasswordInput } from '../../shared/password-input';

@Component({
  selector: 'nx-password-confirm',
  imports: [FormsModule, Modal, PasswordInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal title="Confirma que eres tú" subtitle="Esta acción es delicada. Escribe tu contraseña para continuar." (closed)="ref.close(false)">
      <form id="confirmar-clave" (ngSubmit)="submit()">
        <div class="field">
          <label for="confirm-password">Tu contraseña</label>
          <nx-password-input inputId="confirm-password" name="password" autocomplete="current-password" [(ngModel)]="password" />
          @if (error()) { <span class="field-error" role="alert">{{ error() }}</span> }
        </div>
      </form>
      <ng-container footer>
        <button type="button" class="btn btn-secondary" (click)="ref.close(false)">Cancelar</button>
        <button type="submit" form="confirmar-clave" class="btn btn-primary" [disabled]="busy() || !password()">Continuar</button>
      </ng-container>
    </nx-modal>
  `,
})
class PasswordConfirmDialog {
  private readonly api = inject(Api);
  protected readonly ref = inject<DialogRef<boolean>>(DialogRef);
  protected readonly password = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected async submit(): Promise<void> {
    if (this.busy() || !this.password()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.api.post('/auth/confirm-password', { password: this.password() }), { defaultValue: undefined });
      this.ref.close(true);
    } catch (e) {
      this.error.set((e as ApiError).message);
      // El botón se desactiva mientras comprueba y pierde el foco: sin esto, Escape dejaría de cerrar.
      document.getElementById('confirm-password')?.focus();
    } finally {
      this.busy.set(false);
    }
  }
}

/** Vuelve a pedir la contraseña antes de una acción crítica. Varias peticiones a la vez comparten el mismo diálogo. */
@Injectable({ providedIn: 'root' })
export class PasswordConfirm {
  private readonly injector = inject(Injector);
  private open: Promise<boolean> | null = null;

  ask(): Promise<boolean> {
    this.open ??= firstValueFrom(this.injector.get(Dialog).open<boolean>(PasswordConfirmDialog, { hasBackdrop: false, disableClose: true, ariaLabel: 'Confirma tu contraseña' }).closed, { defaultValue: false })
      .then((ok) => ok === true)
      .finally(() => (this.open = null));
    return this.open;
  }
}
