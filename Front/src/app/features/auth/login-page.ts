import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { PlatformBrand } from '../../core/platform-brand';
import { postLoginDestination } from '../../core/auth/guards';
import { BrandMark } from '../../layout/shared/brand';
import { ICONS } from '../../shared/icons';
import { PasswordInput } from '../../shared/password-input';

@Component({
  selector: 'nx-login-page',
  imports: [FormsModule, LucideDynamicIcon, BrandMark, PasswordInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './login-page.css',
  templateUrl: './login-page.html',
})
export class LoginPage {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly brand = inject(PlatformBrand);

  readonly empresa = input<string>();
  protected readonly noLogo = signal(false);
  readonly volver = input<string>();
  readonly motivo = input<string>();

  protected email = '';
  protected password = '';
  protected totp = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly needsTotp = signal(false);

  protected async submit(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.login(this.email, this.password, this.totp);
      const { url, options } = postLoginDestination(this.router, this.auth, this.volver());
      await this.router.navigateByUrl(url, options);
    } catch (error) {
      const e = error as ApiError;
      if (e.code === 'auth.totp_required') this.needsTotp.set(true);
      if (e.status === 429) {
        this.error.set('Demasiados intentos. Intenta de nuevo en 1 minuto');
      } else if (e.status === 401) {
        this.error.set(
          ['auth.locked_out', 'auth.totp_required', 'auth.totp_invalid'].includes(e.code ?? '')
            ? e.message
            : 'Correo o contraseña incorrectos',
        );
      } else if (e.status === 403) {
        // Por ejemplo, una red que no está permitida.
        this.error.set(e.message);
      } else {
        this.error.set('No pudimos conectar con Nexo. Intenta en unos minutos');
      }
    } finally {
      this.busy.set(false);
    }
  }
}
