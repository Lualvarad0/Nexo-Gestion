import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { AuthStore } from './core/auth/auth-store';
import { SupportSession } from './core/auth/support-session';
import { IdleWatch } from './core/auth/idle-watch';
import { Toasts } from './shared/toasts';
import { Toaster } from './shared/toaster';

@Component({
  selector: 'nx-root',
  imports: [RouterOutlet, Toasts],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:pageshow)': 'restoreSession($event)' },
  template: `<router-outlet />@defer (when toaster.items().length > 0) { <nx-toasts /> }`,
})
export class App {
  protected readonly toaster = inject(Toaster);
  private readonly auth = inject(AuthStore);
  protected readonly support = inject(SupportSession);
  private readonly router = inject(Router);

  constructor() {
    inject(IdleWatch).start();
  }

  protected async restoreSession(event: PageTransitionEvent): Promise<void> {
    if (!event.persisted || !/^\/(app|plataforma|espacios)(?:[/?#]|$)/.test(this.router.url)) return;
    await this.auth.revalidateRestoredSession();
    if (this.auth.isPlatformAdmin() && this.router.url.startsWith('/app')) return;
    if (this.auth.status() === 'anonymous') {
      await this.router.navigate(['/ingresar'], { queryParams: { motivo: this.auth.consumeSessionEnd() ?? 'sesion' }, replaceUrl: true });
    }
  }
}
