import { DestroyRef, Injectable, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { Toaster } from '../../shared/toaster';
import { AuthStore } from './auth-store';

const PANEL = '/plataforma/panel';

/** Salida y vencimiento del modo soporte en esta pestaña y en las demás. */
@Injectable({ providedIn: 'root' })
export class SupportSession {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  private readonly channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('nexo-soporte');
  /** Confirmación de salida abierta. La usan la franja y «Cerrar sesión». */
  readonly leaving = signal(false);
  readonly busy = signal(false);

  constructor() {
    effect(() => {
      const message = this.auth.supportEnded();
      if (message) untracked(() => void this.ended(message));
    });
    if (this.channel) {
      // Otra pestaña cerró o amplió el acceso: el servidor dice en qué quedó.
      this.channel.onmessage = () => { if (this.auth.support()) void this.check(); };
      inject(DestroyRef).onDestroy(() => this.channel?.close());
    }
  }

  /** Pregunta al servidor si el acceso sigue abierto. Si terminó, el aviso y el regreso salen de «supportEnded». */
  async check(): Promise<void> {
    await this.auth.refresh();
    if (this.auth.status() === 'anonymous' && !this.auth.supportEnded()) await this.toPlatform(false);
  }

  async extend(): Promise<void> {
    await this.run(async () => {
      const minutes = this.auth.support()?.extensionMinutes;
      await this.auth.extendSupport();
      this.channel?.postMessage('extended');
      this.toaster.show(`Sesión ampliada ${minutes} min · queda registrado`);
    });
  }

  async leave(): Promise<void> {
    await this.run(async () => {
      const company = this.auth.workspace()?.name;
      const platform = await this.auth.endSupport();
      this.auth.acknowledgeSupportEnd();
      this.leaving.set(false);
      this.channel?.postMessage('ended');
      await this.toPlatform(platform);
      this.toaster.show(`Saliste de ${company ?? 'la empresa'} · sesión de soporte cerrada`);
    });
  }

  private async ended(message: string): Promise<void> {
    this.auth.acknowledgeSupportEnd();
    this.leaving.set(false);
    this.toaster.show(message, 'info');
    // Al abrir la página, los guardas ya eligen el destino.
    if (this.router.url.startsWith('/app')) await this.toPlatform(this.auth.isPlatformAdmin());
  }

  private toPlatform(signedIn: boolean): Promise<boolean> {
    return signedIn
      ? this.router.navigateByUrl(PANEL, { replaceUrl: true })
      : this.router.navigate(['/ingresar'], { queryParams: { volver: PANEL }, replaceUrl: true });
  }

  private async run(action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await action();
    } catch (error) {
      this.toaster.show((error as Error).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
