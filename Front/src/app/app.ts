import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { AuthStore } from './core/auth/auth-store';
import { Toasts } from './shared/ui';

@Component({
  selector: 'nx-root',
  imports: [RouterOutlet, Toasts],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:pageshow)': 'restoreSession($event)' },
  template: `<router-outlet /><nx-toasts />`,
})
export class App {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);

  protected async restoreSession(event: PageTransitionEvent): Promise<void> {
    if (!event.persisted || !/^\/(app|plataforma|espacios)(?:[/?#]|$)/.test(this.router.url)) return;
    await this.auth.revalidateRestoredSession();
    if (this.auth.status() === 'anonymous') {
      await this.router.navigate(['/ingresar'], { queryParams: { motivo: this.auth.consumeSessionEnd() ?? 'sesion' }, replaceUrl: true });
    }
  }
}
