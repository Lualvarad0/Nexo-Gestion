import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';
import { Toaster } from '../../shared/toaster';
import { AuthStore } from './auth-store';

const KEY = 'nexo.actividad';
const EVENTS = ['pointerdown', 'keydown', 'wheel', 'touchstart'] as const;

/** Cierra la sesión tras el tiempo sin uso que fija la plataforma. Las pestañas abiertas comparten la última actividad. */
@Injectable({ providedIn: 'root' })
export class IdleWatch {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  private written = 0;
  private revision = -1;
  private warned = false;

  start(): void {
    for (const event of EVENTS) window.addEventListener(event, () => this.touch(), { passive: true, capture: true });
    window.setInterval(() => void this.check(), 15_000);
    document.addEventListener('visibilitychange', () => { if (!document.hidden) void this.check(); });
  }

  private touch(): void {
    const now = Date.now();
    if (now - this.written < 5_000) return;
    // Al volver después de una siesta del equipo, el primer clic no debe revivir una sesión que ya venció.
    if (this.expired(now)) return void this.check();
    this.written = now;
    this.warned = false;
    localStorage.setItem(KEY, String(now));
  }

  private limit(): number {
    // El modo soporte tiene su propio vencimiento.
    return this.auth.status() === 'authenticated' && !this.auth.support() ? (this.auth.session()?.rules?.idleMinutes ?? 0) * 60_000 : 0;
  }

  private last(): number {
    return Math.max(this.written, Number(localStorage.getItem(KEY)) || 0);
  }

  private expired(now: number): boolean {
    const limit = this.limit();
    return limit > 0 && this.revision === this.auth.sessionRevision() && now - this.last() >= limit;
  }

  async check(): Promise<void> {
    const limit = this.limit();
    if (!limit) return;
    const now = Date.now();
    if (this.revision !== this.auth.sessionRevision()) {
      this.revision = this.auth.sessionRevision();
      this.written = now;
      localStorage.setItem(KEY, String(now));
      return;
    }
    if (this.expired(now)) {
      await this.auth.logout();
      await this.router.navigate(['/ingresar'], { queryParams: { motivo: 'inactividad' }, replaceUrl: true });
    } else if (!this.warned && limit - (now - this.last()) <= 60_000) {
      this.warned = true;
      this.toaster.show('Tu sesión se cerrará en menos de un minuto por inactividad.', 'info');
    }
  }
}
