import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { MONTHS, MONTHS_SHORT, STOCK_STATUS } from '../../shared/labels';
import { EmptyState, Kpi, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { StockApi } from '../../api/stock';

@Component({
  selector: 'nx-stock-summary-page',
  imports: [ResponsiveTable, MobileFilters, PageHeader, Kpi, StatusBadge, EmptyState, Loading, LoadError, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Resumen de stock" subtitle="Existencias, valor y rotación de tu inventario" [icon]="icons.package">
      <a class="btn btn-secondary" routerLink="/app/stock/existencias"><svg [lucideIcon]="icons.list" aria-hidden="true"></svg>Ver existencias</a>
      @if (auth.can('Inventory', 'Create')) {
        <a class="btn btn-primary" routerLink="/app/stock/ingreso"><svg [lucideIcon]="icons.inbox" aria-hidden="true"></svg>Ingresar mercadería</a>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <div class="field">
        <label for="sb">Sucursal</label>
        <select id="sb" class="input" [ngModel]="branch()" (ngModelChange)="branch.set($event)">
          <option value="">Todas</option>
          @for (b of branches.value(); track b.id) {
            <option [value]="b.id">{{ b.name }}</option>
          }
        </select>
      </div>
    </div>
    @if (summary.isLoading() && !summary.hasValue()) {
      <nx-loading />
    } @else if (summary.error()) {
      <nx-load-error message="No pudimos cargar el resumen de stock."><button class="btn btn-sm btn-secondary" (click)="summary.reload()">Reintentar</button></nx-load-error>
    } @else if (summary.value(); as s) {
      <div class="mb-4 grid grid-cols-4 gap-4 max-xl:grid-cols-2">
        <a class="kpi" routerLink="/app/stock/existencias"><nx-kpi label="Unidades en stock" [value]="s.units" [icon]="icons.box" [hint]="s.locationCount + ' ubicaciones'" /></a>
        <a class="kpi" routerLink="/app/stock/existencias"><nx-kpi label="Valor a costo" [value]="(s.value | currency: 'USD' : 'symbol' : '1.0-0') ?? ''" [icon]="icons.package" hint="Inventario actual" /></a>
        <a class="kpi" routerLink="/app/stock/existencias" [queryParams]="{ estado: 'Low' }"><nx-kpi label="Por reponer" [value]="s.lowCount" [icon]="icons.warning" [hint]="s.lowCount ? 'Bajo el mínimo' : 'Todo al día'" /></a>
        <a class="kpi" routerLink="/app/stock/salidas"><nx-kpi label="Salidas del mes" [value]="s.monthOutflow + ' u.'" [icon]="icons.logout" hint="Ventas, salidas y repuestos" /></a>
      </div>
      <div class="mb-4 grid grid-cols-[minmax(0,2fr)_minmax(0,1fr)] gap-4 max-lg:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Lo que más sale este mes</h3></div>
          <table nxResponsiveTable="Resumen de stock" class="data stack">
            <thead><tr><th data-rt="titulo" data-rt-icon="package">Producto</th><th data-rt="dato" class="num">Salidas</th><th data-rt="dato" class="num">Stock</th><th data-rt="estado">Estado</th></tr></thead>
            <tbody>
              @for (p of s.topOutflows; track p.productId) {
                <tr>
                  <td data-label="Producto"><a [routerLink]="['/app/inventario/catalogo', p.productId]"><b>{{ p.name }}</b></a></td>
                  <td data-label="Salidas" class="num">{{ p.outflow }}</td>
                  <td data-label="Stock" class="num">{{ p.stock }}</td>
                  <td data-label="Estado"><nx-status [look]="status[p.status]" /></td>
                </tr>
              }
            </tbody>
          </table>
          <a class="card-more" routerLink="/app/stock/salidas">Ver más<svg [lucideIcon]="icons.chevronRight" aria-hidden="true"></svg></a>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Por reponer</h3></div>
          <div class="px-4 py-1.5">
            @for (p of s.toReplenish; track p.productId) {
              <div class="flex items-center gap-3 border-b border-line py-2.5 last:border-0">
                <span class="min-w-0 flex-1"><b class="text-[13.5px]">{{ p.name }}</b><span class="small muted block">{{ p.stock }} de {{ p.minStock }} mínimo</span></span>
                @if (auth.can('Inventory', 'Create')) {
                  <button class="btn btn-sm btn-secondary" (click)="replenish(p.productId, p.minStock - p.stock)">Ingresar</button>
                }
              </div>
            } @empty {
              <nx-empty [icon]="icons.ok" title="Stock al día" />
            }
          </div>
        </section>
      </div>
      <div class="grid grid-cols-2 gap-4 max-lg:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Existencias por ubicación</h3></div>
          <div class="card-bd">
            @for (l of s.unitsByLocation; track l.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,160px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ l.name }}</span>
                <div class="bar" role="img" [attr.aria-label]="l.value + ' unidades'"><i [style.width.%]="(l.value / maxLocation()) * 100"></i></div>
                <b class="num">{{ l.value }}</b>
              </div>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd">
            <h3>Entradas y salidas por mes</h3>
            <span class="end small flex gap-3">
              <span class="flex items-center gap-1"><i class="inline-block size-3 rounded-sm bg-brand"></i>Entradas</span>
              <span class="flex items-center gap-1"><i class="inline-block size-3 rounded-sm bg-warn"></i>Salidas</span>
            </span>
          </div>
          <div class="card-bd">
            <div class="flex h-44 items-end gap-3" role="img" aria-label="Entradas y salidas de los últimos 6 meses">
              @for (f of s.flows; track f.month) {
                <div class="flex flex-1 flex-col items-center gap-1">
                  <div class="flex h-36 w-full items-end justify-center gap-1">
                    <div class="w-1/3 rounded-t bg-brand" [style.height.%]="(f.entries / maxFlow()) * 100" [attr.title]="f.entries + ' entradas'"></div>
                    <div class="w-1/3 rounded-t bg-warn" [style.height.%]="(f.outflows / maxFlow()) * 100" [attr.title]="f.outflows + ' salidas'"></div>
                  </div>
                  <span class="small muted">{{ monthShort[f.month - 1] }}</span>
                </div>
              }
            </div>
            <table nxResponsiveTable="Historial mensual" class="sr-only">
              <caption>Entradas y salidas por mes</caption>
              <thead><tr><th data-rt="titulo" data-rt-icon="calendar">Mes</th><th data-rt="dato" data-rt-icon="clock">Entradas</th><th data-rt="dato" data-rt-icon="clock">Salidas</th></tr></thead><tbody>
              @for (f of s.flows; track f.month) {
                <tr><td>{{ months[f.month - 1] }} {{ f.year }}</td><td>{{ f.entries }}</td><td>{{ f.outflows }}</td></tr>
              }</tbody>
            </table>
          </div>
        </section>
      </div>
    }
  `,
})
export class StockSummaryPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(StockApi);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly status = STOCK_STATUS;
  protected readonly months = MONTHS;
  protected readonly monthShort = MONTHS_SHORT;
  protected readonly branch = signal('');
  protected readonly branches = rxResource({ stream: () => this.api.branches() });
  protected readonly summary = rxResource({ params: () => this.branch(), stream: ({ params }) => this.api.summary(params || undefined) });
  protected readonly maxLocation = computed(() => Math.max(1, ...(this.summary.value()?.unitsByLocation.map((l) => l.value) ?? [1])));
  protected readonly maxFlow = computed(() => Math.max(1, ...(this.summary.value()?.flows.flatMap((f) => [f.entries, f.outflows]) ?? [1])));

  protected replenish(productId: string, quantity: number): void {
    void this.router.navigate(['/app/stock/ingreso'], { queryParams: { producto: productId, cantidad: Math.max(1, quantity) } });
  }
}
