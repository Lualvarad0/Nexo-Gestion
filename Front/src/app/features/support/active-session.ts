import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  firstValueFrom,
  from,
  fromEvent,
  merge,
  Subject,
  switchMap,
  timer,
  catchError,
  EMPTY,
  map,
} from 'rxjs';
import { AuthApi } from '../../api/auth';
import { AuditApi } from '../platform/audit/audit-data';
import { Toaster } from '../../shared/toaster';

@Component({
  selector: 'nx-active-session',
  styleUrl: '../../layout/company/support-strip/support-strip.css',
  styles: [
    '.strip{border-radius:12px;margin-bottom:14px;flex-wrap:wrap}.text{overflow-wrap:anywhere;white-space:normal}.strip .text b{margin-right:6px}.text span{display:inline;white-space:normal}.back{min-height:44px}@media(max-width:670px){.strip .back{display:block;width:100%}.strip .text{flex-basis:100%}.strip .text span{display:block}.strip{align-items:stretch}}',
  ],
  template: `@if (active(); as a) {
    <section class="strip" aria-label="Sesión de soporte activa">
      <p class="text">
        <b>Modo soporte en {{ a.companyName }}</b>
        <span>{{ a.ticket ? ' · ' + a.ticket : '' }} · {{ a.reason }}</span>
      </p>
      <b class="timer">{{ minutes() }} / {{ duration() }} min</b>
      <button class="back" (click)="resume()">Volver a la empresa</button>
      <button class="back" [disabled]="busy()" (click)="close()">
        Cerrar y volver a Plataforma
      </button>
    </section>
  }`,
})
export class ActiveSession {
  private api = inject(AuthApi);
  private audit = inject(AuditApi);
  private toast = inject(Toaster);
  private refresh = new Subject<void>();
  busy = signal(false);
  private status = toSignal(
    merge(
      timer(0, 15000),
      fromEvent(window, 'focus'),
      fromEvent(window, 'support-opened'),
      this.refresh,
    ).pipe(
      switchMap(() =>
        from(this.api.supportStatus()).pipe(
          map((r) => ({ ...r, at: performance.now() })),
          catchError(() => EMPTY),
        ),
      ),
    ),
  );
  private tick = toSignal(timer(0, 1000), { initialValue: 0 });
  private now = computed(() => {
    this.tick();
    const s = this.status();
    return s ? Date.parse(s.serverNow) + performance.now() - s.at : 0;
  });
  active = computed(() => {
    const a = this.status()?.open;
    return a && Date.parse(a.expiresAt) > this.now() ? a : null;
  });
  minutes = computed(() => Math.floor((this.now() - Date.parse(this.active()!.startedAt)) / 60000));
  duration = computed(() =>
    Math.round(
      (Date.parse(this.active()!.expiresAt) - Date.parse(this.active()!.startedAt)) / 60000,
    ),
  );
  resume() {
    const tab = window.open('', 'nexo-support');
    if (tab?.location.href === 'about:blank') tab.location.href = '/app/inicio';
    tab?.focus();
  }
  async close() {
    const a = this.active();
    if (!a || this.busy()) return;
    const elapsed = this.minutes();
    this.busy.set(true);
    try {
      await firstValueFrom(this.audit.closeSupport(a.grantId));
      this.toast.show(
        'Acceso cerrado · ' +
          (elapsed === 0 ? 'menos de un minuto' : elapsed + ' min') +
          ' · Registrado en Auditoría',
      );
    } catch {
      this.toast.show('No pudimos cerrar el acceso', 'err');
    } finally {
      this.refresh.next();
      this.busy.set(false);
    }
  }
}
