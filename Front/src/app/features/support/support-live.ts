import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, computed, effect, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { AuthStore } from '../../core/auth/auth-store';
import { SupportApi } from './support-api';

@Injectable({ providedIn: 'root' })
export class SupportLive {
  private readonly auth = inject(AuthStore);
  private readonly api = inject(SupportApi);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private connection: HubConnection | null = null;
  private retry: ReturnType<typeof setTimeout> | undefined;
  private readonly badgeRefresh = signal(0);
  private readonly revision = signal(0);
  readonly version = this.revision.asReadonly();
  readonly pendingVersion = signal(0);
  readonly connected = signal(false);
  readonly typing = signal<{ id: string; at: number } | null>(null);
  readonly admin = computed(() => this.auth.isPlatformAdmin());
  readonly available = computed(() =>
    this.auth.status() === 'authenticated' && !this.auth.support() && !!(this.auth.workspace() || this.admin()),
  );
  private readonly identity = computed(() => this.available()
    ? `${this.auth.user()?.id}:${this.auth.workspace()?.id ?? 'admin'}`
    : null);

  readonly summary = rxResource({
    params: () => this.identity() ? { admin: this.admin(), refresh: this.badgeRefresh(), version: this.version() } : undefined,
    stream: ({ params }) => this.api.summary(params.admin),
  });
  readonly unread = computed(() => this.summary.hasValue() ? this.summary.value().noLeidos : 0);

  constructor() {
    effect((cleanup) => {
      if (!this.browser || !this.identity()) return;
      let stopped = false;
      const hub = new HubConnectionBuilder().withUrl('/hubs/soporte', {
        accessTokenFactory: async () => {
          if (this.auth.tokenExpired()) await this.auth.refresh();
          return this.auth.token() ?? '';
        },
      }).withAutomaticReconnect().configureLogging(LogLevel.None).build();
      this.connection = hub;
      const reconnect = () => {
        if (stopped) return;
        this.connected.set(false);
        this.retry = setTimeout(start, 30_000);
      };
      const start = () => void hub.start().then(() => {
        if (stopped) { void hub.stop(); return; }
        this.connected.set(true); this.pendingVersion.update(n => n + 1);
        this.invalidate();
      }).catch(reconnect);
      hub.on('PendientesActualizados', () => this.pendingVersion.update(n => n + 1));
      hub.on('MensajeNuevo', () => this.invalidate());
      hub.on('EstadoCambiado', () => this.invalidate());
      hub.on('Leido', () => this.invalidate());
      hub.on('Escribiendo', (id: string) => this.typing.set({ id, at: Date.now() }));
      hub.onreconnecting(() => this.connected.set(false));
      hub.onreconnected(() => { this.connected.set(true); this.pendingVersion.update(n => n + 1); this.invalidate(); });
      hub.onclose(reconnect);
      start();
      cleanup(() => {
        stopped = true;
        clearTimeout(this.retry);
        this.connected.set(false);
        this.typing.set(null);
        this.connection = null;
        void hub.stop();
      });
    });
  }

  refreshBadge(): void { this.badgeRefresh.update((value) => value + 1); }

  invalidate(): void { this.revision.update((value) => value + 1); }

  room(method: 'Abrir' | 'Salir' | 'Escribiendo', id: string): void {
    if (this.connected()) void this.connection?.invoke(method, id).catch(() => undefined);
  }
}

