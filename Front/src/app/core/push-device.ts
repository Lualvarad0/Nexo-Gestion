import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Api } from '../api/core';
import { AuthStore } from './auth/auth-store';

/** Avisos en este navegador (Web Push). La campana, la activación y Mi perfil comparten el mismo estado. */
@Injectable({ providedIn: 'root' })
export class PushDevice {
  private readonly api = inject(Api);
  private readonly auth = inject(AuthStore);
  private readonly revision = signal(0);
  private readonly id = computed(() => 'nexo.push.' + (this.auth.workspace()?.id ?? (this.auth.isPlatformAdmin() ? 'platform' : undefined)) + '.' + this.auth.user()?.id);

  readonly available = typeof navigator !== 'undefined' && 'serviceWorker' in navigator && 'PushManager' in window;
  readonly busy = signal(false);
  readonly message = signal('');
  readonly subscribed = computed(() => {
    this.revision();
    return this.available && localStorage.getItem(this.id()) === 'yes';
  });

  toggle(): Promise<boolean> {
    return this.set(!this.subscribed());
  }

  /** Devuelve si quedó como se pidió. Si no, `message` explica por qué. */
  async set(enabled: boolean): Promise<boolean> {
    if (this.busy()) return false;
    this.busy.set(true);
    this.message.set('');
    try {
      if (!(enabled ? await this.subscribe() : await this.unsubscribe())) return false;
      this.revision.update((n) => n + 1);
      return true;
    } catch {
      this.message.set('No se pudo actualizar Web Push. Revisa el permiso y la conexión.');
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  private async unsubscribe(): Promise<boolean> {
    await firstValueFrom(this.api.post('/profile/push', { endpoint: null }));
    if (this.available) {
      const sw = await navigator.serviceWorker.getRegistration('/pending/' + this.id() + '/');
      await (await sw?.pushManager.getSubscription())?.unsubscribe();
    }
    localStorage.removeItem(this.id());
    return true;
  }

  private async subscribe(): Promise<boolean> {
    if (!this.available) {
      this.message.set('Este navegador no admite avisos push.');
      return false;
    }
    if ((await Notification.requestPermission()) !== 'granted') {
      this.message.set('Permite las notificaciones en el navegador para activarlas.');
      return false;
    }
    const { key } = await firstValueFrom(this.api.get<{ key: string | null }>('/profile/push'));
    if (!key) {
      this.message.set('Web Push no está configurado en este entorno.');
      return false;
    }
    const sw = await navigator.serviceWorker.register('/pending-sw.js', { scope: '/pending/' + this.id() + '/' });
    const worker = sw.installing ?? sw.waiting;
    if (!sw.active && worker) {
      await new Promise<void>((resolve, reject) => {
        worker.addEventListener('statechange', () => {
          if (worker.state === 'activated') resolve();
          if (worker.state === 'redundant') reject();
        });
      });
    }
    const subscription = await sw.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
    await firstValueFrom(this.api.post('/profile/push', { endpoint: subscription.endpoint }));
    localStorage.setItem(this.id(), 'yes');
    return true;
  }
}
