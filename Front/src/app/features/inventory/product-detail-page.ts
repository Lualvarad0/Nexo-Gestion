import { ResponsiveTable } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, untracked, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SidebarData } from '../../layout/company/sidebar/sidebar-data';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { LOCATION_TYPE, MOVEMENT_TYPE, STOCK_STATUS } from '../../shared/labels';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { MoveDialog } from '../stock/move-dialog';

@Component({
  selector: 'nx-product-detail-page',
  imports: [ResponsiveTable, PageHeader, StatusBadge, EmptyState, Loading, LoadError, MoveDialog, RouterLink, LucideDynamicIcon, DatePipe, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="btn btn-sm btn-ghost mb-2" routerLink="/app/inventario/catalogo"><svg [lucideIcon]="icons.back" aria-hidden="true"></svg>Catálogo de productos</a>
    @if (product.isLoading() && !product.hasValue()) {
      <nx-loading />
    } @else if (product.error()) {
      <nx-load-error message="No pudimos cargar el producto." />
    } @else if (product.value(); as p) {
      <nx-page-header [title]="p.name" [subtitle]="p.code + ' · ' + p.category + ' · ' + p.supplier" [icon]="icons.box">
        <nx-status [look]="stockStatus[p.status]" />
        @if (auth.can('Inventory', 'Edit')) {
          <a class="btn btn-secondary" routerLink="/app/inventario/catalogo" [queryParams]="{ editar: p.id }"><svg [lucideIcon]="icons.edit" aria-hidden="true"></svg>Editar producto</a>
        }
        @if (auth.can('Inventory', 'Create')) {
          <button class="btn btn-secondary" (click)="move.set('exit')"><svg [lucideIcon]="icons.logout" aria-hidden="true"></svg>Registrar salida</button>
        }
        @if (auth.can('Inventory', 'Edit')) {
          <button class="btn btn-primary" (click)="move.set('transfer')"><svg [lucideIcon]="icons.truck" aria-hidden="true"></svg>Trasladar</button>
        }
      </nx-page-header>
      <div class="grid grid-cols-[minmax(0,2fr)_minmax(0,1fr)] items-start gap-4 max-lg:grid-cols-1">
        <div class="flex flex-col gap-3">
          <div class="grid grid-cols-4 gap-3 max-md:grid-cols-2">
            <div class="card p-3.5"><div class="small muted">Disponible total</div><b class="text-[19px]">{{ p.total }} u.</b></div>
            <div class="card p-3.5"><div class="small muted">Costo</div><b class="text-[19px]">{{ p.cost | currency }}</b></div>
            <div class="card p-3.5"><div class="small muted">Precio de contado</div><b class="text-[19px]">{{ p.cashPrice | currency }}</b></div>
            <div class="card p-3.5"><div class="small muted">Precio con tarjeta</div><b class="text-[19px]">{{ p.cardPrice | currency }}</b></div>
          </div>
          <section class="card">
            <div class="card-hd"><h3>Ubicación actual y cantidad</h3></div>
            @if (p.locations.length) {
              <table nxResponsiveTable="Existencias" class="data stack">
                <thead><tr><th data-rt="titulo" data-rt-icon="package">Ubicación</th><th data-rt="secundario">Sucursal</th><th data-rt="importe" class="num">Cantidad</th><th data-rt="estado">Estado</th></tr></thead>
                <tbody>
                  @for (l of p.locations; track l.locationId) {
                    <tr>
                      <td data-label="Ubicación">{{ l.locationName }}</td>
                      <td data-label="Sucursal">{{ l.branchName }}</td>
                      <td data-label="Cantidad" class="num"><b>{{ l.quantity }}</b></td>
                      <td data-label="Estado"><nx-status [look]="stockStatus[l.status]" /></td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <nx-empty [icon]="icons.box" title="Sin stock" text="Registra una entrada para ubicar unidades." />
            }
          </section>
          <section class="card">
            <div class="card-hd"><h3>Historial de movimientos</h3><span class="end small muted">Entradas, salidas, traslados y ventas</span></div>
            <div class="card-bd">
              <ul class="timeline">
                @for (m of p.movements; track m.id) {
                  <li>
                    <div class="flex flex-wrap items-center gap-2">
                      <nx-status [look]="movement[m.type]" />
                      {{ m.quantity }} u. · {{ m.reason }}{{ m.from ? ' · desde ' + m.from : '' }}{{ m.to ? ' · hacia ' + m.to : '' }}
                    </div>
                    <div class="when">{{ m.at | date: 'dd/MM/yyyy HH:mm' }} · {{ m.by }}{{ m.reference ? ' · ' + m.reference : '' }}</div>
                  </li>
                } @empty {
                  <li><div class="muted">Aún no hay movimientos.</div></li>
                }
              </ul>
            </div>
          </section>
        </div>
        <div class="flex flex-col gap-3">
          <section class="card overflow-hidden">
            <div class="card-hd"><h3>Foto del producto</h3></div>
            @if (p.photo; as photo) {
              <img [src]="photo" [alt]="p.name" class="block h-64 w-full object-contain p-3" />
            } @else {
              <nx-empty [icon]="icons.camera" title="Sin foto" />
            }
          </section>
          <section class="card">
            <div class="card-hd"><h3>Datos generales</h3></div>
            <div class="card-bd">
              <dl class="dl">
                <dt>Categoría</dt><dd>{{ p.category }}</dd>
                <dt>Proveedor</dt><dd>{{ p.supplier }}</dd>
                <dt>Stock mínimo</dt><dd>{{ p.minStock }} u.</dd>
                <dt>Precio tarjeta</dt><dd>{{ p.cardPriceIsManual ? 'Valor fijo' : 'Regla de la empresa (+' + auth.workspace()?.cardSurchargePercent + ' %)' }}</dd>
                <dt>Margen contado</dt><dd>{{ margin(p.cost, p.cashPrice) }} %</dd>
              </dl>
            </div>
          </section>
          <section class="card">
            <div class="card-hd"><h3>Números de serie</h3><span class="end small muted">{{ p.tracksSerial ? p.serialsInStock.length + ' en stock' : '' }}</span></div>
            <div class="card-bd">
              @if (p.tracksSerial) {
                <div class="flex flex-wrap gap-1.5">
                  @for (s of p.serialsInStock; track s) {
                    <span class="badge tone-neutral mono"><svg [lucideIcon]="icons.key" aria-hidden="true"></svg>{{ s }}</span>
                  } @empty {
                    <span class="muted">No hay series en stock.</span>
                  }
                </div>
              } @else {
                <p class="muted m-0">Este artículo no se controla por serie.</p>
              }
            </div>
          </section>
        </div>
      </div>
      @if (move(); as kind) {
        <nx-move-dialog [kind]="kind" [productId]="p.id" [locationId]="p.locations[0]?.locationId" (closed)="move.set(null)" (done)="move.set(null); product.reload()" />
      }
    }
  `,
})
export class ProductDetailPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(StockApi);
  protected readonly icons = ICONS;
  protected readonly stockStatus = STOCK_STATUS;
  protected readonly movement = MOVEMENT_TYPE;
  protected readonly locationType = LOCATION_TYPE;
  readonly id = input.required<string>();
  protected readonly product = rxResource({ params: () => this.id(), stream: ({ params }) => this.api.product(params) });
  constructor() {
    const sidebar = inject(SidebarData);
    effect(() => {
      if (!this.product.hasValue()) return;
      const item = this.product.value();
      const route = '/app/inventario/catalogo/' + this.id();
      untracked(() => sidebar.remember({ route, label: item.name }));
    });
  }
  protected readonly move = signal<'exit' | 'transfer' | null>(null);

  protected margin(cost: number, cash: number): number {
    return cash ? Math.round(((cash - cost) / cash) * 100) : 0;
  }
}
