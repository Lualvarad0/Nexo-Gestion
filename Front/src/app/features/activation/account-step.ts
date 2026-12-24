import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import type { ActivationInvitation } from '../../interfaces/auth';
import { isMobile } from '../../shared/contact-number';
import { ICONS } from '../../shared/icons';
import { PasswordInput } from '../../shared/password-input';
import { PASSWORD_RULES } from '../../shared/password-rules';
import { activationSteps } from './activation-shell';

const CLOSED = ['invitation.expired', 'invitation.revoked', 'invitation.already_accepted', 'invitation.invalid'];
const METER = ['', 'Muy débil', 'Débil', 'Casi lista', 'Segura'];

/** Paso 1: datos de acceso. Quien ya tiene cuenta en Nexo solo confirma su contraseña. */
@Component({
  selector: 'nx-account-step',
  imports: [FormsModule, LucideDynamicIcon, PasswordInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./activation-form.css', './account-step.css'],
  templateUrl: './account-step.html',
})
export class AccountStep {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  readonly invitation = input.required<ActivationInvitation>();
  readonly token = input.required<string>();
  /** El enlace dejó de servir mientras se llenaba el formulario. */
  readonly closed = output<void>();

  protected readonly total = computed(() => activationSteps(this.invitation().isOwner).length);
  protected readonly firstName = linkedSignal(() => this.invitation().firstName);
  protected readonly lastName = linkedSignal(() => this.invitation().lastName);
  protected readonly phone = signal('');
  protected readonly phoneTouched = signal(false);
  protected readonly password = signal('');
  protected readonly repeat = signal('');
  protected readonly terms = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected readonly checks = computed(() => PASSWORD_RULES.map((rule) => ({ label: rule.label, ok: rule.test(this.password()) })));
  protected readonly strength = computed(() => (this.password() ? this.checks().filter((check) => check.ok).length : 0));
  protected readonly strengthLabel = computed(() => METER[this.strength()]);
  protected readonly match = computed(() => this.password() === this.repeat());
  protected readonly phoneOk = computed(() => isMobile(this.phone()));
  protected readonly ready = computed(() =>
    this.invitation().accountExists
      ? !!this.password()
      : !!this.firstName().trim() && !!this.lastName().trim() && this.phoneOk() && this.strength() === PASSWORD_RULES.length && this.match() && this.terms());

  protected async submit(): Promise<void> {
    if (this.busy() || !this.ready()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.auth.acceptInvitation(this.token(), this.password(), this.invitation().accountExists ? null : {
        firstName: this.firstName().trim(), lastName: this.lastName().trim(), phone: this.phone().trim(), acceptTerms: this.terms(),
      });
      await this.router.navigateByUrl(this.invitation().isOwner ? '/bienvenida/empresa' : '/bienvenida/avisos', { replaceUrl: true });
    } catch (e) {
      const error = e as ApiError;
      if (error.code && CLOSED.includes(error.code)) this.closed.emit();
      const details = Object.values(error.errors ?? {}).flat();
      this.error.set(details.length ? details.join(' ') : error.message);
    } finally {
      this.busy.set(false);
    }
  }
}
