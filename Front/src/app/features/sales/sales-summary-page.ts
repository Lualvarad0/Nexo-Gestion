import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { MONTHS_SHORT, SALE_PAYMENT_STATUS } from '../../shared/labels';
import { Kpi, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { SaleDetailDialog } from './sale-dialogs';
import { SalesApi } from '../../api/sales';

@Component({
  selector: 'nx-sales-summary-page',
  imports: [ResponsiveTable, MobileFilters, PageHeader, Kpi, Loading, LoadError, StatusBadge, SaleDetailDialog, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Resumen de ventas" subtitle="Facturación, cobros y retiros pendientes" [icon]="icons.receipt">
      @if (auth.can('Sales', 'Create')) {
        <a class="btn btn-primary" routerLink="/app/ventas/nueva"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Registrar venta</a>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <div class="field">
        <label for="rs1">Sucursal</label>
        <select id="rs1" class="input" [ngModel]="branchId()" (ngModelChange)="branchId.set($event)">
          <option value="">Todas</option>
          @for (b of branches(); track b.id) {
            <option [value]="b.id">{{ b.name }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="rs2">Forma de pago</label>
        <select id="rs2" class="input" [ngModel]="method()" (ngModelChange)="method.set($event)">
          <option value="">Todas</option>
          @for (m of methods; track m) {
            <option [value]="m">{{ m }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="rs3">Responsable</label>
        <select id="rs3" class="input" [ngModel]="sellerId()" (ngModelChange)="sellerId.set($event)">
          <option value="">Todos</option>
          @for (p of lookups.value()?.people; track p.id) {
            <option [value]="p.id">{{ p.name }}</option>
          }
        </select>
      </div>
    </div>
    @if (summary.isLoading() && !summary.hasValue()) {
      <nx-loading />
    } @else if (summary.error()) {
      <nx-load-error message="No pudimos cargar el resumen de ventas." />
    } @else if (summary.value(); as s) {
      <div class="mb-4 grid grid-cols-4 gap-4 max-xl:grid-cols-2">
        <a class="kpi" routerLink="/app/ventas/facturas"><nx-kpi label="Ventas del mes" [value]="(s.monthTotal | currency: 'USD' : 'symbol' : '1.0-0') ?? ''" [icon]="icons.receipt" [hint]="s.monthCount + ' facturas · mes anterior ' + (s.previousMonthTotal | currency: 'USD' : 'symbol' : '1.0-0')" /></a>
        <a class="kpi" routerLink="/app/ventas/pagos"><nx-kpi label="Cobrado este mes" [value]="(s.collectedThisMonth | currency: 'USD' : 'symbol' : '1.0-0') ?? ''" [icon]="icons.dollar" hint="Pagos y abonos" /></a>
        <a class="kpi" routerLink="/app/ventas/pagos"><nx-kpi label="Saldo por cobrar" [value]="(s.balance | currency: 'USD') ?? ''" [icon]="icons.warning" [hint]="'Vencido: ' + (s.overdue | currency: 'USD')" /></a>
        <a class="kpi" routerLink="/app/ventas/entregas"><nx-kpi label="Pendientes de retiro" [value]="s.pickups.length" [icon]="icons.clock" [hint]="s.pickups.length ? 'Más antiguo: ' + oldest() + (oldest() === 1 ? ' día' : ' días') : 'Ninguno'" /></a>
      </div>
      @if (s.pickups.length) {
        <div class="alert alert-warn mb-4">
          <svg [lucideIcon]="icons.clock" aria-hidden="true"></svg>
          <div><b>{{ s.pickups.length }} venta(s) pendiente(s) de retiro.</b> {{ pickupText() }}.</div>
          <a class="btn btn-sm btn-secondary ml-auto" routerLink="/app/ventas/entregas">Ver entregas</a>
        </div>
      }
      <div class="mb-4 grid grid-cols-3 gap-4 max-xl:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Ventas y cobros por mes</h3></div>
          <div class="card-bd">
            <div class="flex h-44 items-end gap-3" role="img" [attr.aria-label]="'Ventas y cobros de los últimos 6 meses'">
              @for (m of s.byMonth; track m.month) {
                <div class="flex flex-1 flex-col items-center gap-1">
                  <div class="flex h-36 w-full items-end justify-center gap-1">
                    <div class="w-1/3 rounded-t bg-ok" [style.height.%]="(m.sales / maxMonth()) * 100" [title]="'Ventas ' + (m.sales | currency: 'USD')"></div>
                    <div class="w-1/3 rounded-t bg-brand" [style.height.%]="(m.collected / maxMonth()) * 100" [title]="'Cobros ' + (m.collected | currency: 'USD')"></div>
                  </div>
                  <span class="small muted">{{ months[m.month - 1] }}</span>
                </div>
              }
            </div>
            <div class="small muted mt-2 flex gap-4"><span><i class="mr-1 inline-block size-2.5 rounded-sm bg-ok"></i>Ventas</span><span><i class="mr-1 inline-block size-2.5 rounded-sm bg-brand"></i>Cobros</span></div>
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Forma de pago</h3></div>
          <div class="card-bd">
            @for (v of s.byPaymentMethod; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,120px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="(v.value / maxMethod()) * 100"></i></div><b class="num">{{ v.value | currency: 'USD' : 'symbol' : '1.0-0' }}</b>
              </div>
            } @empty {
              <p class="muted m-0">Sin ventas.</p>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Ventas por sucursal</h3></div>
          <div class="card-bd">
            @for (v of s.byBranch; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,140px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="(v.value / maxBranch()) * 100"></i></div><b class="num">{{ v.value | currency: 'USD' : 'symbol' : '1.0-0' }}</b>
              </div>
            } @empty {
              <p class="muted m-0">Sin ventas.</p>
            }
          </div>
        </section>
      </div>
      <section class="card">
        <div class="card-hd"><h3>Últimas facturas</h3></div>
        <div class="table-wrap border-0">
          <table nxResponsiveTable="Últimas ventas" class="data">
            <tbody>
              @for (f of s.latest; track f.id) {
                <tr data-rt-open class="cursor-pointer hover:bg-muted/50" (click)="open.set(f.id)">
                  <td data-rt="secundario" class="mono small">{{ f.invoice }}</td><td data-rt="titulo" data-rt-icon="receipt">{{ f.customer }}</td><td data-rt="importe" class="num">{{ f.total | currency: 'USD' }}</td><td data-rt="estado"><nx-status [look]="status[f.paymentStatus]" /></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <a class="card-more" routerLink="/app/ventas/facturas">Ver más<svg [lucideIcon]="icons.chevronRight" aria-hidden="true"></svg></a>
      </section>
    }
    @if (open(); as id) {
      <nx-sale-detail-dialog [saleId]="id" (closed)="open.set(null)" (changed)="summary.reload()" />
    }
  `,
})
export class SalesSummaryPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(SalesApi);
  private readonly inventory = inject(StockApi);
  protected readonly icons = ICONS;
  protected readonly status = SALE_PAYMENT_STATUS;
  protected readonly months = MONTHS_SHORT;
  protected readonly methods = ['Contado', 'Transferencia', 'Tarjeta', 'Crédito'];
  protected readonly branchId = signal('');
  protected readonly method = signal('');
  protected readonly sellerId = signal('');
  protected readonly open = signal<string | null>(null);
  protected readonly lookups = rxResource({ stream: () => this.inventory.lookups() });
  protected readonly branches = computed(() => {
    const seen = new Map<string, string>();
    for (const l of this.lookups.value()?.locations ?? []) seen.set(l.branchId, l.branchName);
    return [...seen].map(([id, name]) => ({ id, name }));
  });
  protected readonly summary = rxResource({
    params: () => ({ b: this.branchId(), m: this.method(), s: this.sellerId() }),
    stream: ({ params }) => this.api.summary({ branchId: params.b || undefined, paymentMethod: params.m || undefined, sellerId: params.s || undefined }),
  });
  protected readonly maxMonth = computed(() => Math.max(1, ...(this.summary.value()?.byMonth.flatMap((m) => [m.sales, m.collected]) ?? [1])));
  protected readonly maxMethod = computed(() => Math.max(1, ...(this.summary.value()?.byPaymentMethod.map((v) => v.value) ?? [1])));
  protected readonly maxBranch = computed(() => Math.max(1, ...(this.summary.value()?.byBranch.map((v) => v.value) ?? [1])));
  protected readonly oldest = computed(() => Math.max(0, ...(this.summary.value()?.pickups.map((p) => p.days) ?? [0])));
  protected readonly pickupText = computed(() => (this.summary.value()?.pickups ?? []).map((p) => `${p.customer} (${p.days} ${p.days === 1 ? 'día' : 'días'})`).join(', '));
}
