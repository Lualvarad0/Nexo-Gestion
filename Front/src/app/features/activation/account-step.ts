import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import type { ActivationInvitation } from '../../interfaces/auth';
import { PasswordInput } from '../../shared/password-input';

/** Paso 1: la persona elige su contraseña y entra. */
@Component({
  selector: 'nx-account-step',
  imports: [FormsModule, PasswordInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './activation-form.css',
  template: `
    <form class="frm" (ngSubmit)="submit()">
      <div class="heading">
        <h1>{{ invitation().accountExists ? 'Únete con tu cuenta' : 'Crea tu acceso' }}</h1>
        <p class="lead">{{ invitation().email }}</p>
      </div>
      <div class="field">
        <label for="password">{{ invitation().accountExists ? 'Tu contraseña actual' : 'Contraseña' }}</label>
        <nx-password-input inputId="password" name="password" required [autocomplete]="invitation().accountExists ? 'current-password' : 'new-password'"
          [ngModel]="password()" (ngModelChange)="password.set($event)" />
      </div>
      @if (error()) { <p class="field-error m-0" role="alert">{{ error() }}</p> }
      <div class="actions"><button class="btn btn-primary push" type="submit" [disabled]="busy() || !password()">Continuar</button></div>
    </form>
  `,
})
export class AccountStep {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  readonly invitation = input.required<ActivationInvitation>();
  readonly token = input.required<string>();
  /** El enlace dejó de servir mientras se llenaba el formulario. */
  readonly closed = output<void>();

  protected readonly fullName = computed(() => `${this.invitation().firstName} ${this.invitation().lastName}`.trim() || this.invitation().email.split('@')[0]);
  protected readonly password = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected async submit(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.auth.acceptInvitation(this.token(), this.fullName(), this.password());
      await this.router.navigateByUrl('/app');
    } catch (e) {
      const error = e as ApiError;
      if (error.code === 'invitation.expired' || error.code === 'invitation.revoked' || error.code === 'invitation.already_accepted') this.closed.emit();
      this.error.set([error.message, ...(error.errors['password'] ?? [])].join(' '));
    } finally {
      this.busy.set(false);
    }
  }
}
