import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideBarcode, LucideDynamicIcon, LucideKanban } from '@lucide/angular';
import { ServiceBoardApi } from '../../api/service/service-board-api';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { SERVICE_STATUS } from '../../shared/labels';
import { deviceIcon } from './orders-page';

@Component({
  selector: 'nx-serial-history-page',
  imports: [FormsModule, RouterLink, LucideDynamicIcon, DatePipe, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './orders-page.css',
  styles: `
    .history-search { display:flex; gap:.5rem; max-width:600px; }
    .history-search label { flex:1; }
    .history-card { display:grid; gap:.5rem; padding:1rem; }
    .history-equipment { display:flex; align-items:center; gap:.65rem; }
    .history-card h2, .history-card p { margin:0; }
    .history-timeline { display:grid; gap:.65rem; list-style:none; padding-inline-start:1rem; border-inline-start:2px solid var(--color-line); }
    .history-timeline li { position:relative; padding:.65rem; border:1px solid var(--color-line); border-radius:.6rem; }
    .history-timeline li::before { content:''; position:absolute; inset-inline-start:-1.37rem; top:1rem; width:10px; height:10px; border-radius:50%; background:var(--color-ink-2); }
    .history-timeline li.open { background:var(--tone-bg); border-color:var(--tone-border); }
    .history-timeline li.open::before { background:var(--tone-solid); }
    .history-timeline li a { font-weight:600; color:var(--color-brand); }
    .history-timeline li p { margin-block:.3rem; }
  `,
  template: `
    <div class="flex flex-col gap-4">
      <header class="service-heading">
        <span class="heading-icon"><svg [lucideIcon]="icons.wrench" aria-hidden="true"></svg></span>
        <div><h1>Servicio técnico</h1><p>Consulta los ingresos y la garantía de un equipo.</p></div>
        @if (auth.can('Service', 'Create')) {
          <a class="btn service-register" routerLink="/app/servicio-tecnico/recepcion" [queryParams]="{ serie: serial() || null }">Registrar equipo recibido</a>
        }
      </header>
      <nav class="service-tabs" aria-label="Vistas de servicio técnico">
        <a routerLink="/app/servicio-tecnico"><svg [lucideIcon]="icons.board" aria-hidden="true"></svg>Órdenes</a>
        <a routerLink="/app/servicio-tecnico/historial-serie" aria-current="page"><svg [lucideIcon]="icons.history" aria-hidden="true"></svg>Historial por serie</a>
      </nav>
      <form class="history-search" (ngSubmit)="search()">
        <label class="service-search"><svg [lucideIcon]="icons.barcode" aria-hidden="true"></svg>
          <input type="search" maxlength="60" name="serie" class="input mono" placeholder="Número de serie"
            aria-label="Número de serie" [(ngModel)]="query" (ngModelChange)="debounce()" />
        </label>
        <button class="btn btn-secondary" type="submit">Buscar</button>
      </form>
      @if (history.isLoading()) { <p role="status">Buscando equipo…</p> }
      @else if (history.error()) {
        <p role="alert">No pudimos buscar el historial. <button class="btn btn-secondary" type="button" (click)="history.reload()">Reintentar</button></p>
      } @else if (history.hasValue() && history.value(); as result) {
        @if (result.items[0]; as item) {
          <section class="card history-card">
            <div class="history-equipment">
              <span class="device-icon"><svg [lucideIcon]="device(item.tipoEquipo)" aria-hidden="true"></svg></span>
              <div><h2>{{ item.marca }} {{ item.modelo }}</h2><p>S/N <code>{{ item.serie }}</code> · {{ item.cliente }}</p></div>
            </div>
            <p>{{ result.items.length }} {{ result.items.length === 1 ? 'ingreso al taller' : 'ingresos al taller' }}</p>
            @if (result.garantiaVigenteHasta) {
              <p><span class="order-pill" data-tone="green">Garantía de reparación hasta {{ result.garantiaVigenteHasta | date:'dd/MM/yyyy' }}</span></p>
            }
          </section>
          <ol class="history-timeline" aria-label="Ingresos del equipo">
            @for (item of result.items; track item.id) {
              <li data-tone="blue" [class.open]="item.estado !== 'Delivered'">
                <a [routerLink]="['/app/servicio/ordenes', item.id]">{{ item.codigo }}</a> · {{ statuses[item.estado].label }}
                <p>{{ item.trabajo || item.falla }}</p><small>{{ item.creadoEn | date:'dd/MM/yyyy':'-0500' }} · {{ item.monto | currency:'USD' }}</small>
              </li>
            }
          </ol>
        } @else {
          <section class="card history-card"><h2>No hay equipos con esa serie</h2>
            @if (auth.can('Service', 'Create')) {
              <div><a class="btn service-register" routerLink="/app/servicio-tecnico/recepcion" [queryParams]="{ serie: serial() }">Registrar equipo recibido</a></div>
            }
          </section>
        }
      }
    </div>
  `,
})
export class SerialHistoryPage {
  private readonly api = inject(ServiceBoardApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthStore);
  protected readonly icons = { ...ICONS, board: LucideKanban.icon, barcode: LucideBarcode.icon };
  protected readonly statuses = SERVICE_STATUS;
  protected readonly device = deviceIcon;
  protected query = this.route.snapshot.queryParamMap.get('serie') ?? '';
  protected readonly serial = signal(this.query);
  private timeout?: ReturnType<typeof setTimeout>;
  protected readonly history = rxResource({
    params: () => this.serial() || undefined,
    stream: ({ params }) => this.api.history(params),
  });

  constructor() { inject(DestroyRef).onDestroy(() => clearTimeout(this.timeout)); }

  protected debounce(): void {
    clearTimeout(this.timeout);
    this.timeout = setTimeout(() => this.search(), 400);
  }
  protected search(): void {
    clearTimeout(this.timeout);
    this.serial.set(this.query.trim());
    void this.router.navigate([], { relativeTo: this.route, queryParams: { serie: this.serial() || null }, replaceUrl: true });
  }
}
