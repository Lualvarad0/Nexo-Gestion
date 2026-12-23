import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { SALE_DELIVERY, SALE_PAYMENT_STATUS } from '../../shared/labels';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { PurchasingApi } from '../../api/purchasing';
import { SaleDetailDialog } from './sale-dialogs';
import { SalesApi } from '../../api/sales';

function isoDay(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

@Component({
  selector: 'nx-sales-list-page',
  imports: [ResponsiveTable, MobileFilters, PageHeader, EmptyState, Loading, LoadError, StatusBadge, SaleDetailDialog, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Ventas y facturas" [subtitle]="subtitle()" [icon]="icons.receipt">
      @if (auth.can('Sales', 'Create')) {
        <a class="btn btn-primary" routerLink="/app/ventas/nueva"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Registrar venta</a>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <div class="field">
        <label for="v1">Fecha</label>
        <select id="v1" class="input" [ngModel]="from()" (ngModelChange)="from.set($event)">
          @for (o of dateOptions; track o.value) {
            <option [value]="o.value">{{ o.label }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="v2">Cliente</label>
        <select id="v2" class="input" [ngModel]="customerId()" (ngModelChange)="customerId.set($event)">
          <option value="">Todos</option>
          @for (c of customers.value(); track c.id) {
            <option [value]="c.id">{{ c.name }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="v3">Tipo de cliente</label>
        <select id="v3" class="input" [ngModel]="relationship()" (ngModelChange)="relationship.set($event)">
          <option value="">Todos</option>
          <option value="Cliente final">Cliente final</option>
          <option value="Distribuidor">Distribuidor</option>
          <option value="Instalador aliado">Instalador aliado</option>
        </select>
      </div>
      <div class="field">
        <label for="v4">Ubicación</label>
        <select id="v4" class="input" [ngModel]="locationId()" (ngModelChange)="locationId.set($event)">
          <option value="">Todas</option>
          @for (l of lookups.value()?.locations; track l.id) {
            <option [value]="l.id">{{ l.name }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="v5">Forma de pago</label>
        <select id="v5" class="input" [ngModel]="method()" (ngModelChange)="method.set($event)">
          <option value="">Todas</option>
          @for (m of methods; track m) {
            <option [value]="m">{{ m }}</option>
          }
        </select>
      </div>
    </div>
    @if (sales.isLoading() && !sales.hasValue()) {
      <nx-loading />
    } @else if (sales.error()) {
      <nx-load-error message="No pudimos cargar las ventas." />
    } @else if (sales.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Facturas" class="data stack">
          <thead><tr><th data-rt="secundario">Factura</th><th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="titulo" data-rt-icon="receipt">Cliente</th><th data-rt="oculta">Ubicación</th><th data-rt="dato" data-rt-icon="receipt">Forma de pago</th><th data-rt="oculta">Responsable</th><th data-rt="dato" data-rt-icon="dollar" class="num">Valor</th><th data-rt="estado">Cobro</th><th data-rt="oculta">Entrega</th></tr></thead>
          <tbody>
            @for (s of sales.value(); track s.id) {
              <tr data-rt-open class="cursor-pointer hover:bg-muted/50" [class.bg-brand-50]="s.id === highlight()" (click)="open.set(s.id)">
                <td data-label="Factura">
                  <button class="mono font-semibold text-brand-hover hover:underline" (click)="$event.stopPropagation(); open.set(s.id)">{{ s.invoice }}</button>
                </td>
                <td data-label="Fecha" class="whitespace-nowrap">{{ s.soldAt | date: 'dd/MM/yyyy' }}</td>
                <td data-label="Cliente"><span>{{ s.customer }}<span class="sub">{{ s.relationship }}</span></span></td>
                <td data-label="Ubicación">{{ s.location }}</td>
                <td data-label="Forma de pago">{{ s.paymentMethod }}</td>
                <td data-label="Responsable">{{ s.soldBy }}</td>
                <td data-label="Valor" class="num">
                  <b>{{ s.total | currency: 'USD' }}</b>
                  @if (s.balance > 0) {
                    <span class="sub">Saldo {{ s.balance | currency: 'USD' }}</span>
                  }
                </td>
                <td data-label="Cobro"><nx-status [look]="payStatus[s.paymentStatus]" /></td>
                <td data-label="Entrega"><nx-status [look]="delivery[s.delivery]" /></td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card">
        <nx-empty [icon]="icons.receipt" title="No hay ventas con estos filtros" text="Cambia el rango de fechas o el tipo de cliente.">
          <button class="btn btn-secondary" (click)="clear()">Borrar filtros</button>
        </nx-empty>
      </div>
    }
    @if (open(); as id) {
      <nx-sale-detail-dialog [saleId]="id" (closed)="open.set(null)" (changed)="sales.reload()" />
    }
  `,
})
export class SalesListPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(SalesApi);
  private readonly inventory = inject(StockApi);
  private readonly purchasing = inject(PurchasingApi);
  protected readonly icons = ICONS;
  protected readonly payStatus = SALE_PAYMENT_STATUS;
  protected readonly delivery = SALE_DELIVERY;
  protected readonly methods = ['Contado', 'Tarjeta', 'Transferencia', 'Crédito'];

  /** ?factura=<id> abre el detalle (al registrar una venta) y la resalta. */
  readonly factura = input<string>();
  protected readonly highlight = computed(() => this.factura() ?? null);
  protected readonly open = linkedSignal<string | null>(() => this.factura() ?? null);

  private readonly today = new Date();
  protected readonly dateOptions = [
    { value: '', label: 'Todas las fechas' },
    { value: isoDay(this.today), label: 'Hoy' },
    { value: isoDay(new Date(this.today.getFullYear(), this.today.getMonth(), this.today.getDate() - 7)), label: 'Últimos 7 días' },
    { value: isoDay(new Date(this.today.getFullYear(), this.today.getMonth(), 1)), label: 'Este mes' },
  ];
  protected readonly from = signal('');
  protected readonly customerId = signal('');
  protected readonly relationship = signal('');
  protected readonly locationId = signal('');
  protected readonly method = signal('');

  protected readonly customers = rxResource({ stream: () => this.purchasing.customerLookup() });
  protected readonly lookups = rxResource({ stream: () => this.inventory.lookups() });
  protected readonly sales = rxResource({
    params: () => ({ from: this.from(), customerId: this.customerId(), relationship: this.relationship(), locationId: this.locationId(), paymentMethod: this.method() }),
    stream: ({ params }) =>
      this.api.list({
        from: params.from || undefined,
        customerId: params.customerId || undefined,
        relationship: params.relationship || undefined,
        locationId: params.locationId || undefined,
        paymentMethod: params.paymentMethod || undefined,
      }),
  });
  protected readonly subtitle = computed(() => {
    const list = this.sales.value() ?? [];
    const total = list.reduce((a, s) => a + s.total, 0);
    const balance = list.reduce((a, s) => a + s.balance, 0);
    const money = (v: number) => v.toLocaleString('es-EC', { style: 'currency', currency: 'USD' });
    return `${list.length} facturas · ${money(total)} facturado · ${money(balance)} por cobrar`;
  });

  protected clear(): void {
    this.from.set('');
    this.customerId.set('');
    this.relationship.set('');
    this.locationId.set('');
    this.method.set('');
  }
}
