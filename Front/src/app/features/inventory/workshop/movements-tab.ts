import { ResponsiveTable, MobileFilters } from '../../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDownload, LucideDynamicIcon, LucideRotateCcwClock } from '@lucide/angular';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { MovementRow, MovementType } from '../../../interfaces/inventory/workshop-contracts';
import { EmptyState, LoadError, Loading } from '../../../shared/ui';
import { downloadCsv, MOVEMENT_LOOK, withUnit } from './inventory-format';
import { InventoryState } from './inventory-state';

/** Pestaña «Movimientos»: libro de movimientos con filtros y exportación a Excel. */
@Component({
  selector: 'nx-movements-tab',
  imports: [ResponsiveTable, MobileFilters, FormsModule, LucideDynamicIcon, RouterLink, DatePipe, EmptyState, Loading, LoadError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  template: `
    <section class="card" aria-labelledby="mv-title">
      <h2 id="mv-title" class="sr-only">Movimientos</h2>
      <div nxMobileFilters class="toolbar">
        <select class="input" style="width: auto" aria-label="Tipo de movimiento" [ngModel]="type()" (ngModelChange)="type.set($event)">
          <option value="">Todos los tipos</option>
          @for (t of types; track t[0]) { <option [value]="t[0]">{{ t[1].text }}</option> }
        </select>
        <div class="field" style="margin: 0"><label class="sr-only" for="mv-from">Desde</label>
          <input id="mv-from" class="input" type="date" [ngModel]="from()" (ngModelChange)="from.set($event)" /></div>
        <div class="field" style="margin: 0"><label class="sr-only" for="mv-to">Hasta</label>
          <input id="mv-to" class="input" type="date" [ngModel]="to()" (ngModelChange)="to.set($event)" /></div>
        <input class="input" style="width: 160px" aria-label="Filtrar por orden (ST-1058)" placeholder="Orden (ST-1058)" [ngModel]="order()" (ngModelChange)="order.set($event)" />
        @if (article()) {
          <button type="button" class="tag" data-tone="blue" style="cursor: pointer" (click)="article.set('')">{{ articleName() }} ✕</button>
        }
        <button type="button" class="btn btn-sm btn-secondary" style="margin-left: auto" [disabled]="!rows().length" (click)="export()">
          <svg [lucideIcon]="i.download" aria-hidden="true"></svg> Exportar a Excel</button>
      </div>
      @if (list.isLoading() && !list.hasValue()) {
        <div class="empty-row"><nx-loading /></div>
      } @else if (list.error()) {
        <div class="empty-row"><nx-load-error message="No pudimos cargar los movimientos." /></div>
      } @else if (!rows().length) {
        <div class="empty-row"><nx-empty [icon]="i.history" title="Sin movimientos con estos filtros" /></div>
      } @else {
        <div class="scroll-x">
          <table nxResponsiveTable="Movimientos de taller" class="inv-table">
            <thead><tr><th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="estado">Tipo</th><th data-rt="titulo" data-rt-icon="package">Artículo</th><th data-rt="importe" class="num">Cantidad</th><th data-rt="secundario">Referencia</th></tr></thead>
            <tbody>
              @for (m of rows(); track m.id) {
                <tr>
                  <td style="white-space: nowrap">{{ m.fecha | date: 'dd/MM/yyyy HH:mm' }}</td>
                  <td><span class="tag" [attr.data-tone]="look[m.tipo].tone">{{ label(m) }}</span></td>
                  <td><b>{{ m.articulo }}</b><span class="muted-sm mono">{{ m.codigo }}</span></td>
                  <td class="num" [class.err-txt]="m.cantidad < 0">{{ signed(m) }}</td>
                  <td>
                    <span>{{ reference(m) }}</span>
                    @if (m.ordenId) {
                      <a class="muted-sm" [routerLink]="['/app/servicio/ordenes', m.ordenId]">{{ m.ordenCodigo }}</a>
                    }
                    <span class="muted-sm">{{ m.usuario }}</span>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </section>
  `,
})
export class MovementsTab {

  private readonly api = inject(WorkshopApi);
  private readonly state = inject(InventoryState);
  /** ?articulo=<id> desde «Ver movimientos» de un artículo. */
  readonly articulo = input<string>();
  protected readonly i = { download: LucideDownload.icon, history: LucideRotateCcwClock.icon };
  protected readonly look = MOVEMENT_LOOK;
  protected readonly types = Object.entries(MOVEMENT_LOOK) as [MovementType, { text: string }][];

  protected readonly type = signal('');
  protected readonly from = signal('');
  protected readonly to = signal('');
  protected readonly order = signal('');
  protected readonly article = linkedSignal(() => this.articulo() ?? '');

  protected readonly list = rxResource({
    params: () => ({ tipo: this.type(), desde: this.from(), hasta: this.to(), articuloId: this.article(), v: this.state.version() }),
    stream: ({ params }) => this.api.movements(params),
  });
  protected readonly rows = computed(() => {
    const items = this.list.hasValue() ? this.list.value() : [];
    const code = this.order().trim().toUpperCase();
    return code ? items.filter((m) => m.ordenCodigo?.includes(code)) : items;
  });
  protected readonly articleName = computed(() => this.rows()[0]?.articulo ?? 'Artículo');

  protected label(m: MovementRow): string {
    if (m.tipo === 'Transfer' && m.destino) return m.referencia?.startsWith('Devolución') ? 'Devolución de kit' : `Traspaso a ${m.destino}`;
    return this.look[m.tipo].text;
  }

  protected signed(m: MovementRow): string {
    const text = withUnit(Math.abs(m.cantidad), m.unidad);
    if (m.tipo === 'Transfer' || m.tipo === 'Reserve' || m.tipo === 'ReleaseReservation') return text;
    return (m.cantidad < 0 ? '−' : '+') + text;
  }

  protected reference(m: MovementRow): string {
    if (m.tipo === 'Adjustment') return `${m.motivo}${m.destino ? ' · ' + m.destino : ''}`;
    if (m.tipo === 'Transfer') return `${m.origen ?? ''} → ${m.destino ?? ''}`;
    return [m.referencia, m.motivo !== this.look[m.tipo].text ? m.motivo : null].filter(Boolean).join(' · ') || '—';
  }

  protected export(): void {
    downloadCsv('movimientos-inventario.csv', ['Fecha', 'Tipo', 'Código', 'Artículo', 'Cantidad', 'Unidad', 'Origen', 'Destino', 'Referencia', 'Orden', 'Usuario'],
      this.rows().map((m) => [new Date(m.fecha).toLocaleString('es-EC'), this.label(m), m.codigo, m.articulo, m.cantidad, m.unidad,
        m.origen, m.destino, this.reference(m), m.ordenCodigo, m.usuario]));
  }
}
