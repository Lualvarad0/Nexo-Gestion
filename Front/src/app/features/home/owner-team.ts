import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';

interface Member {
  id: string;
  name: string;
  role: string;
  initials: string;
  deliveries: number | null;
  sales: number | null;
  visitsToday: number;
  openOrders: number;
  capacity: number;
}

@Component({
  selector: 'nx-owner-team',
  imports: [RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-labelledby="owner-team-title">
      <header>
        <span class="symbol" data-tone="green"><svg [lucideIcon]="icons.users" aria-hidden="true"></svg></span>
        <h2 id="owner-team-title">Tu equipo esta semana</h2>
        <a routerLink="/app/equipo">Ver equipo</a>
      </header>
      @if (team.hasValue()) {
        <ul>
          @for (member of team.value(); track member.id) {
            @let load = 100 * member.openOrders / member.capacity;
            <li>
              <span class="avatar" aria-hidden="true">{{ member.initials }}</span>
              <div class="person">
                <strong>{{ member.name }}</strong>
                <small>{{ member.role }}</small>
                <small>
                  @if (member.deliveries !== null) {
                    {{ member.deliveries }} {{ member.deliveries === 1 ? 'entrega' : 'entregas' }} ·
                  }
                  @if (member.sales !== null) {
                    {{ member.sales }} {{ member.sales === 1 ? 'venta' : 'ventas' }} ·
                  }
                  {{ member.visitsToday }} {{ member.visitsToday === 1 ? 'visita' : 'visitas' }} hoy
                </small>
              </div>
              <div class="workload">
                <meter [attr.aria-label]="'Carga de ' + member.name" [attr.max]="member.capacity"
                  [attr.value]="member.openOrders < member.capacity ? member.openOrders : member.capacity"
                  [attr.data-tone]="load >= 85 ? 'red' : load >= 50 ? 'amber' : 'green'"></meter>
                <small>{{ member.openOrders }} {{ member.openOrders === 1 ? 'abierta' : 'abiertas' }}</small>
              </div>
            </li>
          } @empty {
            <li>No hay integrantes activos para esta sucursal.</li>
          }
        </ul>
      } @else if (team.isLoading()) {
        <p role="status">Cargando equipo…</p>
      } @else if (team.error()) {
        <p role="alert">No pudimos cargar el equipo. <button class="btn btn-secondary btn-sm" type="button" (click)="team.reload()">Reintentar</button></p>
      }
    </section>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    section { height: 100%; border-radius: 12px; }
    header { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 12px 16px; border-bottom: 1px solid var(--color-line); }
    h2 { margin: 0; font-size: 15px; font-weight: 600; }
    header a { margin-inline-start: auto; font-size: 13px; }
    ul { max-height: 300px; overflow-y: auto; scrollbar-width: thin; list-style: none; padding: 6px 16px; margin: 0; }
    li { display: flex; align-items: center; gap: 9px; padding: 8px 0; }
    li + li { border-top: 1px solid var(--color-line); }
    .symbol, .avatar { display: grid; place-items: center; flex: none; width: 30px; height: 30px; border-radius: 8px; background: var(--tone-bg); color: var(--tone-solid); }
    .symbol svg { width: 16px; height: 16px; }
    .avatar { border-radius: 50%; background: var(--color-brand-600); color: white; font-size: 11px; font-weight: 600; }
    .person { flex: 1; min-width: 0; overflow-wrap: anywhere; }
    strong, small { display: block; line-height: 1.35; }
    strong { font-size: 13px; }
    small { color: var(--color-ink-2); font-size: 12px; }
    .workload { flex: none; width: 68px; text-align: end; }
    meter { width: 100%; height: 8px; }
    meter::-webkit-meter-bar { border: none; background: var(--color-line); }
    meter::-webkit-meter-optimum-value { background: var(--tone-solid); }
    meter::-moz-meter-bar { background: var(--tone-solid); }
    p { margin: 12px 16px; }
  `,
})
export class OwnerTeam {
  private readonly auth = inject(AuthStore);
  private readonly http = inject(HttpClient);
  readonly branch = input.required<string>();
  protected readonly icons = ICONS;
  protected readonly team = rxResource({
    params: () => ({ company: this.auth.workspace()?.id, branch: this.branch() }),
    stream: ({ params }) => this.http.get<Member[]>('/api/inicio/propietario/equipo', {
      params: params.branch ? { sucursalId: params.branch } : {},
    }),
  });
}
