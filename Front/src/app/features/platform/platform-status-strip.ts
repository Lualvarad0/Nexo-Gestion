import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, fromEvent, merge, of, switchMap, map, timer } from 'rxjs';
import { DOCUMENT } from '@angular/common';
import { PlatformApi } from '../../api/platform';

@Component({
  selector: 'nx-platform-status-strip',
  imports: [RouterLink],
  styleUrl: './platform-status-strip.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="pt-system" aria-label="Estado del sistema">
      <div class="pt-system-head"><strong>Estado del sistema</strong><a routerLink="/plataforma/estado">Ver estado del sistema <span aria-hidden="true">→</span></a></div>
      @if (status.isLoading()) {
        <p class="muted mb-0">Consultando los servicios…</p>
      } @else if (status.error()) {
        <div class="pt-system-error" role="alert">No se pudo consultar el estado. <button type="button" class="btn btn-sm btn-secondary" (click)="status.reload()">Reintentar</button></div>
      } @else {
        <div class="pt-system-items">
          @for (service of status.value() ?? []; track service.name) {
            <div class="pt-system-item" [class.degraded]="service.status === 'degradado'" [class.down]="service.status === 'caído'">
              <span class="pt-system-dot" [attr.data-state]="service.status" aria-hidden="true"></span>
              <strong>{{ service.name }}</strong><span>{{ service.metric }}</span>
            </div>
          }
        </div>
      }
    </section>
  `,
})
export class PlatformStatusStrip {
  private readonly api = inject(PlatformApi);
  private readonly document = inject(DOCUMENT);
  protected readonly status = rxResource({
    stream: () => merge(
      of(this.document.visibilityState),
      fromEvent(this.document, 'visibilitychange').pipe(map(() => this.document.visibilityState)),
    ).pipe(switchMap(visibility => visibility === 'visible'
      ? timer(0, 60_000).pipe(switchMap(() => this.api.systemStatus()))
      : EMPTY)),
  });
}
