import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { ORDER_STATUS, PAYMENT_METHODS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, Kpi, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import type { CustomerOrder } from '../../interfaces/purchasing';
import { PurchasingApi } from '../../api/purchasing';
import { DateField } from '../../shared/date';

interface DraftLine {
  productId: string;
  quantity: number;
  unitPrice: number | null;
}

function messageOf(e: unknown): string {
  const err = e as ApiError;
  return [err.message, ...Object.values(err.errors ?? {}).map((v) => v[0])].join(' ');
}

function todayPlus(days: number): string {
  const d = new Date();
  d.setDate(d.getDate() + days);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

@Component({
  selector: 'nx-customer-orders-page',
  imports: [DateField, ResponsiveTable, MobileFilters, PageHeader, EmptyState, Kpi, Loading, LoadError, StatusBadge, Modal, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Pedidos de clientes" subtitle="Productos comprometidos con clientes: reservas, abonos y despacho" [icon]="icons.clipboard">
      @if (auth.can('CustomerOrders', 'Create')) {
        <button class="btn btn-primary" (click)="openCreate()"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Nuevo pedido</button>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <label class="flex items-center gap-2 self-end pb-2 text-[13px]">
        <input type="checkbox" [ngModel]="openOnly()" (ngModelChange)="openOnly.set($event)" />Solo pedidos abiertos
      </label>
    </div>
    @if (orders.isLoading() && !orders.hasValue()) {
      <nx-loading />
    } @else if (orders.error()) {
      <nx-load-error message="No pudimos cargar los pedidos." />
    } @else if (orders.value(); as list) {
      <div class="mb-4 grid grid-cols-4 gap-4 max-xl:grid-cols-2">
        <div class="kpi"><nx-kpi label="Pedidos abiertos" [value]="totals().open" [icon]="icons.clipboard" [hint]="totals().late + ' atrasados'" /></div>
        <div class="kpi"><nx-kpi label="Listos para despacho" [value]="totals().ready" [icon]="icons.truck" hint="Reservados por completo" /></div>
        <div class="kpi"><nx-kpi label="Saldo por cobrar" [value]="(totals().balance | currency: 'USD' : 'symbol' : '1.0-0') ?? ''" [icon]="icons.waiting" hint="Pedidos abiertos" /></div>
        <div class="kpi"><nx-kpi label="Unidades sin reservar" [value]="totals().unreserved" [icon]="icons.package" hint="Esperan stock o compra" /></div>
      </div>
      @if (list.length) {
        <div class="table-wrap">
          <table nxResponsiveTable="Pedidos" class="data stack">
            <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Pedido</th><th data-rt="secundario">Cliente</th><th data-rt="dato" data-rt-icon="calendar">Para el</th><th data-rt="dato" class="num">Reservado</th><th data-rt="dato" class="num">Total</th><th data-rt="importe" class="num">Saldo</th><th data-rt="estado">Estado</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
            <tbody>
              @for (o of list; track o.id) {
                @let open = o.status !== 'Delivered' && o.status !== 'Cancelled';
                <tr>
                  <td data-label="Pedido">
                    <button class="mono inline-flex items-center gap-1 font-semibold text-brand-hover hover:underline" (click)="toggle(o.id)" [attr.aria-expanded]="expanded() === o.id">{{ o.code }}</button>
                  </td>
                  <td data-label="Cliente"><b>{{ o.customer }}</b></td>
                  <td data-label="Para el" class="whitespace-nowrap">
                    {{ o.requiredOn | date: 'dd/MM/yyyy' : 'UTC' }}
                    @if (o.scheduledDeliveryOn) {
                      <span class="sub">Despacho {{ o.scheduledDeliveryOn | date: 'dd/MM/yyyy' : 'UTC' }}</span>
                    }
                  </td>
                  <td data-label="Reservado" class="num">{{ o.reservedUnits }} / {{ o.units }}</td>
                  <td data-label="Total" class="num">{{ o.total | currency: 'USD' }}</td>
                  <td data-label="Saldo" class="num">{{ o.balance | currency: 'USD' }}</td>
                  <td data-label="Estado"><nx-status [look]="statuses[o.status]" /></td>
                  <td data-label="Acciones">
                    @if (open && o.status === 'ReadyForDispatch' && auth.can('Sales', 'Create')) {
                      <a class="btn btn-sm btn-primary mb-1" routerLink="/app/ventas/nueva" [queryParams]="{ pedido: o.id }">Facturar</a>
                    }
                    @if (open && auth.can('CustomerOrders', 'Edit')) {
                      <div class="flex flex-wrap gap-1">
                        @if (o.balance > 0) {
                          <button class="btn btn-sm btn-secondary" (click)="openPayment(o)">Registrar abono</button>
                        }
                        @if (o.reservedUnits < o.units) {
                          <button class="btn btn-sm btn-secondary" [disabled]="busy()" (click)="run(api.reserve(o.id), 'Reserva actualizada con el stock disponible.')">Reservar stock</button>
                        }
                        @if (o.reservedUnits === o.units && o.status !== 'ReadyForDispatch') {
                          <button class="btn btn-sm btn-primary" (click)="openReady(o)">Listo para despacho</button>
                        }
                        @if (o.paid === 0) {
                          <button class="btn btn-sm btn-ghost" (click)="cancelling.set(o)">Cancelar</button>
                        }
                      </div>
                    }
                  </td>
                </tr>
                @if (expanded() === o.id) {
                  <tr class="bg-muted/40">
                    <td colspan="8">
                      <div class="grid grid-cols-2 gap-4 max-lg:grid-cols-1">
                        <table nxResponsiveTable="Detalle del pedido" class="data">
                          <thead><tr><th data-rt="titulo" data-rt-icon="package">Producto</th><th data-rt="dato" class="num">Cantidad</th><th data-rt="dato" class="num">Reservado</th><th data-rt="importe" class="num">Precio</th></tr></thead>
                          <tbody>
                            @for (l of o.lines; track l.productId) {
                              <tr><td>{{ l.name }} <span class="small muted mono">{{ l.code }}</span></td><td class="num">{{ l.quantity }}</td><td class="num">{{ l.reserved }}</td><td class="num">{{ l.unitPrice | currency: 'USD' }}</td></tr>
                            }
                          </tbody>
                        </table>
                        <div>
                          <b class="mb-1 block text-[13px]">Abonos</b>
                          @for (p of o.payments; track $index) {
                            <div class="small flex justify-between border-b border-line py-1.5"><span>{{ p.at | date: 'dd/MM/yyyy' }} · {{ p.method }} · {{ p.by }}</span><b class="num">{{ p.amount | currency: 'USD' }}</b></div>
                          } @empty {
                            <p class="small muted m-0">Sin abonos.</p>
                          }
                          @if (o.notes) {
                            <p class="small muted mt-2 mb-0">Notas: {{ o.notes }}</p>
                          }
                        </div>
                      </div>
                    </td>
                  </tr>
                }
              }
            </tbody>
          </table>
        </div>
      } @else {
        <div class="card"><nx-empty [icon]="icons.clipboard" title="No hay pedidos" /></div>
      }
    }

    @if (creating()) {
      <nx-modal title="Nuevo pedido de cliente" subtitle="Se reserva el stock disponible; lo que falte queda pendiente" [wide]="true" (closed)="creating.set(false)">
        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        @if (lookups.value(); as opt) {
          <div class="form-grid">
            <div class="field">
              <label for="cp1">Cliente <span class="req">*</span></label>
              <select id="cp1" class="input" [(ngModel)]="draft.customerId">
                <option value="" disabled>Elige un cliente</option>
                @for (c of customers.value(); track c.id) {
                  <option [value]="c.id">{{ c.name }} · {{ c.idNumber }}</option>
                }
              </select>
            </div>
            <div class="field"><label for="cp2">Fecha requerida <span class="req">*</span></label><nx-date-field inputId="cp2" rule="entrega" required [(ngModel)]="draft.requiredOn" /></div>
            <div class="field">
              <label for="cp3">Abono inicial</label>
              <input id="cp3" class="input num" type="number" min="0" step="0.01" placeholder="0,00" [(ngModel)]="draft.initialPayment" />
            </div>
            <div class="field">
              <label for="cp4">Forma de pago del abono</label>
              <select id="cp4" class="input" [(ngModel)]="draft.paymentMethod">
                @for (m of methods; track m) {
                  <option [value]="m">{{ m }}</option>
                }
              </select>
            </div>
            <div class="field col-span-full"><label for="cp5">Notas</label><input id="cp5" class="input" [(ngModel)]="draft.notes" /></div>
          </div>
          <div class="table-wrap mt-4">
            <table nxResponsiveTable="Pedidos" class="data">
              <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Producto</th><th data-rt="dato" class="num w-28">Cantidad</th><th data-rt="dato" data-rt-icon="dollar" class="num w-36">Precio unitario</th><th data-rt="accion" class="w-12"><span class="sr-only">Quitar</span></th></tr></thead>
              <tbody>
                @for (l of draftLines(); track $index; let i = $index) {
                  <tr>
                    <td>
                      <label class="sr-only" [for]="'cl' + i">Producto</label>
                      <select [id]="'cl' + i" class="input" [(ngModel)]="l.productId">
                        <option value="" disabled>Elige un producto</option>
                        @for (p of opt.products; track p.id) {
                          <option [value]="p.id">{{ p.name }} · {{ p.code }}</option>
                        }
                      </select>
                    </td>
                    <td><label class="sr-only" [for]="'cq' + i">Cantidad</label><input [id]="'cq' + i" class="input num" type="number" min="1" [(ngModel)]="l.quantity" /></td>
                    <td><label class="sr-only" [for]="'cc' + i">Precio unitario</label><input [id]="'cc' + i" class="input num" type="number" min="0" step="0.01" [placeholder]="priceOf(l.productId)" [(ngModel)]="l.unitPrice" /></td>
                    <td>
                      @if (draftLines().length > 1) {
                        <button class="icon-btn size-8!" (click)="removeLine(i)" aria-label="Quitar producto"><svg [lucideIcon]="icons.close" aria-hidden="true"></svg></button>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <div class="mt-2.5 flex flex-wrap items-center gap-3">
            <button class="btn btn-sm btn-secondary" (click)="addLine()"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Agregar producto</button>
            <label class="flex items-center gap-2 text-[13px]"><input type="checkbox" [(ngModel)]="draft.reserve" />Reservar stock disponible</label>
            <span class="small muted ml-auto">Total: <b>{{ draftTotal() | currency: 'USD' }}</b> · precio de contado</span>
          </div>
        } @else {
          <nx-loading />
        }
        <ng-container footer>
          <button class="btn btn-secondary" (click)="creating.set(false)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="busy() || !draft.customerId || !draft.requiredOn" (click)="create()"><svg [lucideIcon]="icons.check" aria-hidden="true"></svg>Confirmar pedido</button>
        </ng-container>
      </nx-modal>
    }

    @if (paying(); as o) {
      <nx-modal [title]="'Abono a ' + o.code" [subtitle]="o.customer + ' · saldo ' + (o.balance | currency: 'USD')" (closed)="paying.set(null)">
        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        <div class="form-grid">
          <div class="field"><label for="ab1">Monto <span class="req">*</span></label><input id="ab1" class="input num" type="number" min="0.01" step="0.01" [max]="o.balance" [(ngModel)]="paymentAmount" /></div>
          <div class="field">
            <label for="ab2">Forma de pago</label>
            <select id="ab2" class="input" [(ngModel)]="paymentMethod">
              @for (m of methods; track m) {
                <option [value]="m">{{ m }}</option>
              }
            </select>
          </div>
        </div>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="paying.set(null)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="busy() || !(paymentAmount > 0)" (click)="pay(o)">Registrar abono</button>
        </ng-container>
      </nx-modal>
    }

    @if (readying(); as o) {
      <nx-modal [title]="o.code + ' listo para despacho'" [subtitle]="o.customer" (closed)="readying.set(null)">
        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        <div class="field"><label for="rd1">Fecha programada de entrega</label><nx-date-field inputId="rd1" rule="entrega" [(ngModel)]="scheduledOn" /></div>
        <p class="small muted mb-0 mt-2">Cuando esté listo, usa «Facturar» para registrar la venta y la entrega.</p>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="readying.set(null)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="busy()" (click)="ready(o)">Marcar listo</button>
        </ng-container>
      </nx-modal>
    }

    @if (cancelling(); as o) {
      <nx-modal [title]="'Cancelar ' + o.code" (closed)="cancelling.set(null)">
        <p class="m-0">Se libera la reserva de {{ o.reservedUnits }} unidades del pedido de <b>{{ o.customer }}</b>.</p>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="cancelling.set(null)">Volver</button>
          <button class="btn btn-danger" [disabled]="busy()" (click)="cancel(o)">Cancelar pedido</button>
        </ng-container>
      </nx-modal>
    }
  `,
})
export class CustomerOrdersPage {

  protected readonly auth = inject(AuthStore);
  protected readonly api = inject(PurchasingApi);
  private readonly inventory = inject(StockApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly statuses = ORDER_STATUS;
  protected readonly methods = PAYMENT_METHODS;

  protected readonly openOnly = signal(false);
  protected readonly expanded = signal<string | null>(null);
  protected readonly orders = rxResource({ params: () => this.openOnly(), stream: ({ params }) => this.api.customerOrders(params) });
  protected readonly lookups = rxResource({ stream: () => this.inventory.lookups() });
  protected readonly customers = rxResource({ stream: () => this.api.customerLookup() });
  protected readonly totals = computed(() => {
    const open = (this.orders.value() ?? []).filter((o) => o.status !== 'Delivered' && o.status !== 'Cancelled');
    return {
      open: open.length,
      late: open.filter((o) => o.status === 'Late').length,
      ready: open.filter((o) => o.status === 'ReadyForDispatch').length,
      balance: open.reduce((a, o) => a + o.balance, 0),
      unreserved: open.reduce((a, o) => a + o.units - o.reservedUnits, 0),
    };
  });

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly creating = signal(false);
  protected readonly paying = signal<CustomerOrder | null>(null);
  protected readonly readying = signal<CustomerOrder | null>(null);
  protected readonly cancelling = signal<CustomerOrder | null>(null);
  protected readonly draftLines = signal<DraftLine[]>([]);
  protected draft = { customerId: '', requiredOn: '', initialPayment: null as number | null, paymentMethod: PAYMENT_METHODS[0], notes: '', reserve: true };
  protected paymentAmount = 0;
  protected paymentMethod = PAYMENT_METHODS[0];
  protected scheduledOn = '';

  protected toggle(id: string): void {
    this.expanded.update((x) => (x === id ? null : id));
  }

  protected openCreate(): void {
    this.error.set(null);
    this.draft = { customerId: '', requiredOn: todayPlus(7), initialPayment: null, paymentMethod: PAYMENT_METHODS[0], notes: '', reserve: true };
    this.draftLines.set([{ productId: '', quantity: 1, unitPrice: null }]);
    this.creating.set(true);
  }

  protected addLine(): void {
    this.draftLines.update((l) => [...l, { productId: '', quantity: 1, unitPrice: null }]);
  }

  protected removeLine(i: number): void {
    this.draftLines.update((l) => l.filter((_, x) => x !== i));
  }

  protected priceOf(productId: string): string {
    const p = this.lookups.value()?.products.find((x) => x.id === productId);
    return p ? p.cashPrice.toFixed(2) : '';
  }

  // Método (no computed): las líneas se editan en sitio con ngModel.
  protected draftTotal(): number {
    const products = this.lookups.value()?.products ?? [];
    return this.draftLines().reduce((sum, l) => {
      const price = isBlank(l.unitPrice) ? (products.find((p) => p.id === l.productId)?.cashPrice ?? 0) : Number(l.unitPrice);
      return sum + (Number(l.quantity) || 0) * price;
    }, 0);
  }

  protected async create(): Promise<void> {
    const lines = this.draftLines().filter((l) => l.productId);
    if (!lines.length) {
      this.error.set('Agrega al menos un producto.');
      return;
    }
    const payment = isBlank(this.draft.initialPayment) ? null : Number(this.draft.initialPayment);
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(
        this.api.createCustomerOrder({
          customerId: this.draft.customerId,
          requiredOn: this.draft.requiredOn,
          reserve: this.draft.reserve,
          initialPayment: payment,
          paymentMethod: payment ? this.draft.paymentMethod : null,
          notes: this.draft.notes.trim() || null,
          lines: lines.map((l) => ({ productId: l.productId, quantity: Number(l.quantity), unitPrice: isBlank(l.unitPrice) ? null : Number(l.unitPrice) })),
        }),
      );
      this.toaster.show('Pedido confirmado.');
      this.creating.set(false);
      this.orders.reload();
    } catch (e) {
      this.error.set(messageOf(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected openPayment(o: CustomerOrder): void {
    this.error.set(null);
    this.paymentAmount = o.balance;
    this.paymentMethod = PAYMENT_METHODS[0];
    this.paying.set(o);
  }

  protected async pay(o: CustomerOrder): Promise<void> {
    if (await this.submit(this.api.addPayment(o.id, Number(this.paymentAmount), this.paymentMethod), 'Abono registrado.')) this.paying.set(null);
  }

  protected openReady(o: CustomerOrder): void {
    this.error.set(null);
    this.scheduledOn = o.requiredOn;
    this.readying.set(o);
  }

  protected async ready(o: CustomerOrder): Promise<void> {
    if (await this.submit(this.api.ready(o.id, this.scheduledOn || null), `${o.code} listo para despacho.`)) this.readying.set(null);
  }

  protected async cancel(o: CustomerOrder): Promise<void> {
    await this.run(this.api.cancelCustomerOrder(o.id), `Pedido ${o.code} cancelado.`);
    this.cancelling.set(null);
  }

  /** Acción dentro de un diálogo: el error se muestra en el diálogo. */
  private async submit(call: Observable<void>, message: string): Promise<boolean> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(call, { defaultValue: undefined });
      this.toaster.show(message);
      this.orders.reload();
      return true;
    } catch (e) {
      this.error.set(messageOf(e));
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  protected async run(call: Observable<void>, message: string): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(call, { defaultValue: undefined });
      this.toaster.show(message);
      this.orders.reload();
    } catch (e) {
      this.toaster.show(messageOf(e), 'err');
    } finally {
      this.busy.set(false);
    }
  }
}

function isBlank(v: number | null | undefined): boolean {
  return v === null || v === undefined || `${v}` === '';
}
