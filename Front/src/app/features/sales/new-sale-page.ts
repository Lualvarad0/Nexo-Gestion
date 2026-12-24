import { ResponsiveTable } from '../../shared/responsive';
import { CustomerFlow } from '../customers/customer-quick';
import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ICONS } from '../../shared/icons';
import { PAYMENT_METHODS, SALE_METHODS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { parseSerials } from '../../shared/serials';
import { apiMessage } from './sale-dialogs';
import type { SaleProduct } from '../../interfaces/sales';
import { SalesApi } from '../../api/sales';
import { DateField } from '../../shared/date';

interface Item {
  productId: string;
  quantity: number;
  serials: string;
}

function isoDay(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

@Component({
  selector: 'nx-new-sale-page',
  imports: [DateField, ResponsiveTable, PageHeader, EmptyState, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="btn btn-ghost btn-sm mb-2" routerLink="/app/ventas/facturas"><svg [lucideIcon]="icons.back" aria-hidden="true"></svg>Ventas</a>
    <nx-page-header title="Registrar venta" subtitle="El precio cambia según la forma de pago y el stock se descuenta de la ubicación de venta" [icon]="icons.receipt" />
    @if (options.isLoading() && !options.hasValue()) {
      <nx-loading />
    } @else if (options.error()) {
      <nx-load-error message="No pudimos cargar productos, clientes y ubicaciones." />
    } @else if (options.value(); as opt) {
      <div class="grid grid-cols-[minmax(0,2fr)_minmax(280px,1fr)] items-start gap-4 max-lg:grid-cols-1">
        <div class="flex flex-col gap-4">
          <section class="card">
            <div class="card-hd"><h3>1. Cliente y ubicación de venta</h3></div>
            <div class="card-bd form-grid">
              <div class="field">
                <label for="nv1">Cliente <span class="req">*</span></label>
                <select id="nv1" class="input" [ngModel]="customerId()" (ngModelChange)="setCustomer($event)">
                  <option value="" disabled>Elige un cliente</option>
                  @for (c of opt.customers; track c.id) {
                    <option [value]="c.id">{{ c.name }} · {{ c.idNumber }}</option>
                  }
                </select>
              <button type="button" class="btn btn-secondary" (click)="newCustomer()">+ Cliente nuevo</button>
                @if (customer(); as c) {
                  <span class="small muted">{{ c.relationship }} · Saldo {{ c.balance | currency: 'USD' }}</span>
                }
              </div>
              <div class="field">
                <label for="nv2">Vender desde</label>
                <select id="nv2" class="input" [ngModel]="locationId()" (ngModelChange)="locationId.set($event)">
                  @for (l of opt.locations; track l.id) {
                    <option [value]="l.id">{{ l.name }} · {{ l.branchName }}</option>
                  }
                </select>
              </div>
              @if (customerOrders().length) {
                <div class="field col-span-full">
                  <label for="nv0">Facturar un pedido del cliente</label>
                  <select id="nv0" class="input" [ngModel]="orderId()" (ngModelChange)="setOrder($event)">
                    <option value="">No, venta directa</option>
                    @for (o of customerOrders(); track o.id) {
                      <option [value]="o.id">{{ o.code }} · {{ o.total | currency: 'USD' }} · abonado {{ o.paid | currency: 'USD' }}</option>
                    }
                  </select>
                  <span class="small muted">Se usan los productos y precios del pedido; su reserva se convierte en salida y sus abonos pasan a la factura.</span>
                </div>
              }
            </div>
          </section>

          <section class="card">
            <div class="card-hd">
              <h3>2. Productos</h3>
              @if (!order()) {
                <span class="end flex flex-wrap items-center gap-2">
                  <label class="sr-only" for="nv3">Producto a agregar</label>
                  <select id="nv3" class="input w-72 max-w-full" [(ngModel)]="toAdd">
                    @for (p of opt.products; track p.id) {
                      <option [value]="p.id">{{ p.name }} ({{ stockAt(p) }} disp.)</option>
                    }
                  </select>
                  <button class="btn btn-secondary" (click)="add()"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Agregar</button>
                </span>
              }
            </div>
            @if (items().length) {
              <div class="table-wrap border-0">
                <table nxResponsiveTable="Productos de la venta" class="data">
                  <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Producto</th><th data-rt="dato" class="num">Disponible</th><th data-rt="dato" class="num w-24">Cant.</th><th data-rt="dato" class="num">Precio {{ isCard() && !order() ? 'tarjeta' : order() ? 'del pedido' : 'contado' }}</th><th data-rt="importe" class="num">Subtotal</th><th data-rt="accion" class="w-12"><span class="sr-only">Quitar</span></th></tr></thead>
                  <tbody>
                    @for (it of items(); track it.productId; let i = $index) {
                      @let p = product(it.productId);
                      <tr>
                        <td>
                          {{ p?.name }}<span class="sub mono">{{ p?.code }}</span>
                          @if (p?.tracksSerial) {
                            <label class="sr-only" [for]="'ns' + i">Series de {{ p?.name }}</label>
                            <input [id]="'ns' + i" class="input mono mt-1" placeholder="Series vendidas (opcional, separadas por coma)" [(ngModel)]="it.serials" />
                          }
                        </td>
                        <td class="num" [class.text-err]="it.quantity > available(it.productId)">{{ available(it.productId) }}</td>
                        <td>
                          <label class="sr-only" [for]="'nq' + i">Cantidad de {{ p?.name }}</label>
                          <input [id]="'nq' + i" class="input num" type="number" min="1" [disabled]="!!order()" [ngModel]="it.quantity" (ngModelChange)="setQty(i, $event)" />
                        </td>
                        <td class="num">{{ price(it.productId) | currency: 'USD' }}</td>
                        <td class="num"><b>{{ price(it.productId) * it.quantity | currency: 'USD' }}</b></td>
                        <td>
                          @if (!order()) {
                            <button class="icon-btn size-8!" (click)="remove(i)" [attr.aria-label]="'Quitar ' + p?.name"><svg [lucideIcon]="icons.close" aria-hidden="true"></svg></button>
                          }
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            } @else {
              <nx-empty [icon]="icons.box" title="Agrega productos" text="Elige un producto arriba. Verás el stock de la ubicación de venta." />
            }
          </section>

          <section class="card">
            <div class="card-hd"><h3>3. Forma de pago y entrega</h3></div>
            <div class="card-bd">
              <div class="mb-3 flex flex-wrap gap-2" role="group" aria-label="Forma de pago">
                @for (m of methods(); track m) {
                  <button class="chip" [class.on]="method() === m" [attr.aria-pressed]="method() === m" (click)="setMethod(m)">{{ m }}</button>
                }
              </div>
              <div class="form-grid">
                <div class="field">
                  <label for="nv5">Entrega</label>
                  <select id="nv5" class="input" [ngModel]="pendingPickup()" (ngModelChange)="pendingPickup.set($event === true || $event === 'true')">
                    <option [ngValue]="false">Se entrega ahora</option>
                    <option [ngValue]="true">Pendiente de retiro por el cliente</option>
                  </select>
                </div>
                @if (pendingPickup()) {
                  <div class="field"><label for="nv6">Fecha prevista de retiro</label><nx-date-field inputId="nv6" rule="entrega" [(ngModel)]="pickupOn" /></div>
                }
              </div>
              @if (pendingPickup()) {
                <p class="small mt-1.5 mb-2.5 text-warn">Quedará en Entregas con recordatorios hasta registrar quién la retira.</p>
              }
              <p class="small muted m-0">
                @if (order()) {
                  Se respetan los precios acordados en el pedido.
                } @else if (isCard()) {
                  Precio con tarjeta: valor fijo del producto o contado + {{ opt.cardSurchargePercent }} % según la regla de la empresa.
                } @else {
                  Precio de contado aplicado.
                }
              </p>
            </div>
          </section>
        </div>

        <aside class="card sticky top-20 max-lg:static">
          <div class="card-hd"><h3>Resumen</h3></div>
          <div class="card-bd">
            <dl class="dl grid-cols-[1fr_auto]!">
              <dt>Factura</dt><dd class="mono">{{ opt.nextInvoice }}</dd>
              <dt>Cliente</dt><dd>{{ customer()?.name ?? '—' }}</dd>
              <dt>Ubicación</dt><dd>{{ locationName() }}</dd>
              <dt>IVA</dt><dd>{{opt.pricing.rate}} % {{opt.pricing.included?'incluido':'adicional'}}</dd>
              <dt>Forma de pago</dt><dd>{{ method() }}</dd>
            </dl>
            <hr class="my-3 border-line" />
            <div class="flex items-center justify-between"><span>Total</span><b class="text-[22px]">{{ total() | currency: 'USD' }}</b></div>
            @if (orderPaid() > 0) {
              <div class="small mt-1 flex justify-between"><span>Abonos del pedido</span><span>{{ orderPaid() | currency: 'USD' }}</span></div>
            }
            <div class="field mt-3">
              <label for="nv4">Pago recibido ahora</label>
              <input id="nv4" class="input num" type="number" min="0" step="0.01" [ngModel]="paid()" (ngModelChange)="paidInput.set($event)" />
            </div>
            @if (isCredit() || paid() > 0) {
              <div class="field mt-2">
                <label for="nv7">Pagado con</label>
                <select id="nv7" class="input" [(ngModel)]="paidWith">
                  @for (m of paidMethods(); track m) {
                    <option [value]="m">{{ m }}</option>
                  }
                </select>
              </div>
            }
            <div class="mt-2 flex items-center justify-between">
              <span>Saldo pendiente</span>
              <b [class.text-warn]="balance() > 0" [class.text-ok]="balance() <= 0">{{ balance() | currency: 'USD' }}</b>
            </div>
            @if (error(); as e) {
              <div class="alert alert-err mt-3" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
            }
            <button class="btn btn-primary mt-4 w-full" [disabled]="!customer() || !items().length" (click)="confirm()">
              <svg [lucideIcon]="icons.check" aria-hidden="true"></svg>Registrar venta y factura
            </button>
            @if (!customer() || !items().length) {
              <p class="small muted mt-2 mb-0">Selecciona un cliente y al menos un producto.</p>
            }
          </div>
        </aside>
      </div>

      @if (confirming()) {
        <nx-modal title="Confirmar venta" (closed)="confirming.set(false)">
          <p class="mt-0">Se registrará la factura para <b>{{ finalConsumer?'Consumidor final':customer()?.name }}</b> por <b>{{ total() | currency: 'USD' }}</b>.</p>
          <b>Salida de inventario desde {{ locationName() }}</b>
          @for (it of items(); track it.productId) {
            @let p = product(it.productId);
            <div class="flex justify-between border-b border-line py-1.5">
              <span>{{ p?.name }}</span><span>{{ stockAt(p) }} → <b>{{ stockAt(p) - it.quantity }}</b></span>
            </div>
          }
          <div class="mt-2.5 flex justify-between"><span>Pago registrado</span><b>{{ orderPaid() + paid() | currency: 'USD' }}</b></div>
          <div class="flex justify-between"><span>Saldo a cuenta del cliente</span><b>{{ balance() | currency: 'USD' }}</b></div>
          <ng-container footer>
            <button class="btn btn-secondary" (click)="confirming.set(false)">Volver</button>
            <button class="btn btn-primary" [disabled]="busy()" (click)="save()">Confirmar venta</button>
          </ng-container>
        </nx-modal>
      }
    }
  `,
})
export class NewSalePage {
  private readonly customerFlow=inject(CustomerFlow);
  protected async newCustomer(){
    const c=await this.customerFlow.quick();
    if(c){this.options.reload();this.setCustomer(c.id);}
  }
  protected finalConsumer=false;
  private readonly api = inject(SalesApi);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly methods = computed(()=>[...SALE_METHODS,'Cheque'].filter(m=>this.options.value()?.paymentMethods.includes(
    m.startsWith('Crédito')?'Crédito':m==='Contado'?'Efectivo':m)));

  /** ?cliente=<id> preselecciona el cliente; ?pedido=<id> factura ese pedido. */
  readonly cliente = input<string>();
  readonly pedido = input<string>();

  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly customerId = signal('');
  protected readonly locationId = signal('');
  protected readonly orderId = signal('');
  protected readonly method = signal('Contado');
  protected readonly items = signal<Item[]>([]);
  protected readonly pendingPickup = signal(false);
  protected readonly paidInput = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly confirming = signal(false);
  protected toAdd = '';
  protected pickupOn = isoDay(new Date(Date.now() + 2 * 86_400_000));
  protected paidWith = 'Efectivo';

  protected readonly customer = computed(() => this.options.value()?.customers.find((c) => c.id === this.customerId()) ?? null);
  protected readonly customerOrders = computed(() => (this.options.value()?.orders ?? []).filter((o) => o.customerId === this.customerId()));
  protected readonly order = computed(() => this.customerOrders().find((o) => o.id === this.orderId()) ?? null);
  protected readonly isCard = computed(() => this.method() === 'Tarjeta');
  protected readonly isCredit = computed(() => this.method().startsWith('Crédito'));
  protected readonly orderPaid = computed(() => this.order()?.paid ?? 0);
  protected readonly total = computed(() => {
    const policy=this.options.value()?.pricing;
    if(!policy)return 0;
    const cents=this.items().reduce((a,it)=>a+Math.round(this.price(it.productId)*100)*it.quantity,0);
    const unit=policy.rounding==='Unidad'?100:1;
    const factor=10000+(policy.included?0:Math.round(policy.rate*100));
    return Math.round(cents*factor/(10000*unit))*unit/100;
  });
  protected readonly paid = computed(() => {
    const due = Math.max(0, this.total() - this.orderPaid());
    const typed = this.paidInput();
    if (typed === null || `${typed}` === '') return this.isCredit() ? 0 : due;
    return Math.min(due, Math.max(0, Number(typed)));
  });
  protected readonly balance = computed(() => Math.max(0, Math.round((this.total() - this.orderPaid() - this.paid()) * 100) / 100));
  protected readonly paidMethods = computed(()=>PAYMENT_METHODS.filter(m=>this.options.value()?.paymentMethods.includes(m)));

  constructor() {
    // Valores iniciales cuando llegan las opciones (y los parámetros de la dirección).
    effect(() => {
      const opt = this.options.value();
      if (!opt) return;
      untracked(() => {
        if(!this.methods().includes(this.method())) this.setMethod(this.methods()[0]??'');
        if(!this.paidMethods().includes(this.paidWith))this.paidWith=this.paidMethods()[0]??'';
        if (!this.locationId()) this.locationId.set(opt.locations.find((l) => l.type === 'Store')?.id ?? opt.locations[0]?.id ?? '');
        if (!this.toAdd) this.toAdd = opt.products[0]?.id ?? '';
        const order = opt.orders.find((o) => o.id === this.pedido());
        if (order && !this.orderId()) {
          this.setCustomer(order.customerId);
          this.setOrder(order.id);
        } else if (this.cliente() && !this.customerId()) {
          this.setCustomer(this.cliente()!);
        }
      });
    });
  }

  protected product(id: string): SaleProduct | undefined {
    return this.options.value()?.products.find((p) => p.id === id);
  }

  protected stockAt(p: SaleProduct | undefined): number {
    return p?.stockByLocation[this.locationId()] ?? 0;
  }

  /** Lo que se puede vender desde la ubicación: su stock, sin tocar lo reservado para otros pedidos. */
  protected available(productId: string): number {
    const p = this.product(productId);
    if (!p) return 0;
    const reservedHere = this.order()?.lines.find((l) => l.productId === productId)?.reserved ?? 0;
    return Math.min(this.stockAt(p), p.available + reservedHere);
  }

  protected price(productId: string): number {
    const fromOrder = this.order()?.lines.find((l) => l.productId === productId);
    if (fromOrder) return fromOrder.unitPrice;
    const p = this.product(productId);
    return p ? (this.isCard() ? p.cardPrice : p.cashPrice) : 0;
  }

  protected locationName(): string {
    return this.options.value()?.locations.find((l) => l.id === this.locationId())?.name ?? '';
  }

  protected setCustomer(id: string): void {
    this.customerId.set(id);
    if (this.order()?.customerId !== id) this.setOrder('');
  }

  protected setOrder(id: string): void {
    this.orderId.set(id);
    this.paidInput.set(null);
    const order = this.order();
    this.items.set(order ? order.lines.map((l) => ({ productId: l.productId, quantity: l.quantity, serials: '' })) : []);
  }

  protected setMethod(m: string): void {
    this.method.set(m);
    this.paidInput.set(null);
    this.paidWith = m.startsWith('Crédito') ? 'Transferencia' : m === 'Contado' ? 'Efectivo' : m;
    if(!this.paidMethods().includes(this.paidWith))this.paidWith=this.paidMethods()[0]??'';
  }

  protected add(): void {
    if (!this.toAdd) return;
    this.paidInput.set(null);
    this.items.update((list) =>
      list.some((i) => i.productId === this.toAdd)
        ? list.map((i) => (i.productId === this.toAdd ? { ...i, quantity: i.quantity + 1 } : i))
        : [...list, { productId: this.toAdd, quantity: 1, serials: '' }],
    );
  }

  protected setQty(index: number, value: number): void {
    this.paidInput.set(null);
    this.items.update((list) => list.map((it, i) => (i === index ? { ...it, quantity: Math.max(1, Number(value) || 1) } : it)));
  }

  protected remove(index: number): void {
    this.paidInput.set(null);
    this.items.update((list) => list.filter((_, i) => i !== index));
  }

  protected async confirm(): Promise<void> {
    this.error.set(null);
    const short = this.items().find((it) => it.quantity > this.available(it.productId));
    if (short) {
      this.error.set(`Stock insuficiente de ${this.product(short.productId)?.name} en ${this.locationName()}.`);
      return;
    }
    const choice=await this.customerFlow.complete(this.customerId());
    if(choice==='cancel')return;
    this.finalConsumer=choice==='final';
    this.confirming.set(true);
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    try {
      const created = await firstValueFrom(
        this.api.create({
          customerId: this.customerId(),
          finalConsumer:this.finalConsumer,
          locationId: this.locationId(),
          paymentMethod: this.method(),
          lines: this.items().map((it) => ({ productId: it.productId, quantity: it.quantity, serials: parseSerials(it.serials) })),
          amountPaid: this.paid(),
          paidWith: this.paid() > 0 ? this.paidWith : null,
          pendingPickup: this.pendingPickup(),
          pickupOn: this.pendingPickup() ? this.pickupOn || null : null,
          customerOrderId: this.orderId() || null,
        }),
      );
      this.toaster.show(
        this.pendingPickup()
          ? `Venta ${created.invoice} registrada. Queda pendiente de retiro.`
          : `Venta ${created.invoice} registrada. Stock descontado de ${this.locationName()}.`,
      );
      await this.router.navigate(['/app/ventas/facturas'], { queryParams: { factura: created.id } });
    } catch (e) {
      this.confirming.set(false);
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
