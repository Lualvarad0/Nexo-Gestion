import { ResponsiveTable } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { toApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { PAYMENT_METHODS, SALE_DELIVERY, SALE_PAYMENT_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { LoadError, Loading, StatusBadge, Toaster } from '../../shared/ui';
import { SalesApi } from '../../api/sales';

export function apiMessage(e: unknown): string {
  const err = toApiError(e);
  return [err.message, ...Object.values(err.errors ?? {}).map((v) => v[0])].join(' ');
}

/** Registra un pago completo o un abono a una factura. */
@Component({
  selector: 'nx-sale-payment-dialog',
  imports: [Modal, FormsModule, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal title="Registrar pago" [subtitle]="invoice() + ' · saldo ' + (balance() | currency: 'USD')" (closed)="closed.emit()">
      @if (error(); as e) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
      }
      <div class="form-grid">
        <div class="field"><label for="sp1">Valor <span class="req">*</span></label><input id="sp1" class="input num" type="number" min="0.01" step="0.01" [max]="balance()" [(ngModel)]="amount" /></div>
        <div class="field">
          <label for="sp2">Método</label>
          <select id="sp2" class="input" [(ngModel)]="method">
            @for (m of methods(); track m) {
              <option [value]="m">{{ m }}</option>
            }
          </select>
        </div>
      </div>
      <p class="small muted mb-0 mt-2">{{ amount >= balance() ? 'Se registrará como pago completo.' : 'Se registrará como abono; la factura queda con saldo.' }}</p>
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button class="btn btn-primary" [disabled]="busy() || !method || !(amount > 0)" (click)="save()">Registrar pago</button>
      </ng-container>
    </nx-modal>
  `,
})
export class SalePaymentDialog implements OnInit {
  private readonly api = inject(SalesApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly methods = signal<string[]>([]);
  readonly saleId = input.required<string>();
  readonly invoice = input.required<string>();
  readonly balance = input.required<number>();
  readonly closed = output();
  readonly saved = output();
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected amount = 0;
  protected method = '';

  ngOnInit(): void {
    this.amount = this.balance();
    this.api.options().subscribe({
      next: options => {
        const methods=PAYMENT_METHODS.filter(m=>options.paymentMethods.includes(m));
        this.method=methods.includes('Transferencia')?'Transferencia':methods[0]??'';
        this.methods.set(methods);
      },
      error:()=>this.error.set('No se pudieron cargar las formas de pago.')
    });
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.pay(this.saleId(), Number(this.amount), this.method), { defaultValue: undefined });
      this.toaster.show(`Pago de $${Number(this.amount).toFixed(2)} registrado.`);
      this.saved.emit();
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}

/** Detalle de una factura con sus productos, salidas de inventario y pagos. */
@Component({
  selector: 'nx-sale-detail-dialog',
  imports: [ResponsiveTable, Modal, Loading, LoadError, StatusBadge, SalePaymentDialog, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (sale.value(); as s) {
      <nx-modal [title]="'Factura ' + s.invoice" [subtitle]="(s.soldAt | date: 'dd/MM/yyyy HH:mm') + ' · ' + s.soldBy" [wide]="true" (closed)="closed.emit()">
        <div class="grid grid-cols-2 gap-4 max-md:grid-cols-1">
          <dl class="dl">
            <dt>Cliente</dt>
            <dd>
              @if (auth.can('Customers')) {
                <a [routerLink]="['/app/clientes/directorio', s.customerId]" (click)="closed.emit()">{{ s.customer }}</a>
              } @else {
                {{ s.customer }}
              }
            </dd>
            <dt>Identificación</dt><dd class="mono">{{ s.customerIdNumber }}</dd>
            <dt>Forma de pago</dt><dd>{{ s.paymentMethod }}</dd>
            @if (s.customerOrder) {
              <dt>Pedido</dt><dd class="mono">{{ s.customerOrder }}</dd>
            }
          </dl>
          <dl class="dl">
            <dt>Cobro</dt><dd><nx-status [look]="payStatus[s.paymentStatus]" /></dd>
            <dt>Entrega</dt><dd><nx-status [look]="delivery[s.delivery]" /></dd>
            <dt>Pagado</dt><dd>{{ s.paid | currency: 'USD' }} de {{ s.total | currency: 'USD' }}</dd>
            @if (s.balance > 0) {
              <dt>Vence</dt><dd>{{ s.dueOn | date: 'dd/MM/yyyy' : 'UTC' }}</dd>
            }
          </dl>
        </div>
        <hr class="my-4 border-line" />
        <b>Productos y salida de inventario</b>
        <div class="table-wrap mt-2">
          <table nxResponsiveTable="Detalle de venta" class="data">
            <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Producto</th><th data-rt="dato" class="num">Cant.</th><th data-rt="dato" data-rt-icon="dollar" class="num">Precio</th><th data-rt="importe" class="num">Subtotal</th><th data-rt="secundario">Salida desde</th></tr></thead>
            <tbody>
              @for (l of s.lines; track l.productId) {
                <tr>
                  <td>{{ l.name }} <span class="small muted mono">{{ l.code }}</span>
                    @if (l.serials.length) {
                      <span class="sub mono">{{ l.serials.join(', ') }}</span>
                    }
                  </td>
                  <td class="num">{{ l.quantity }}</td>
                  <td class="num">{{ l.unitPrice | currency: 'USD' }}</td>
                  <td class="num"><b>{{ l.subtotal | currency: 'USD' }}</b></td>
                  <td>{{ s.location }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        @if (s.payments.length) {
          <b class="mt-4 block">Pagos</b>
          @for (p of s.payments; track $index) {
            <div class="small flex justify-between border-b border-line py-1.5"><span>{{ p.at | date: 'dd/MM/yyyy HH:mm' }} · {{ p.method }} · {{ p.kind }} · {{ p.by }}</span><b class="num">{{ p.amount | currency: 'USD' }}</b></div>
          }
        }
        <ng-container footer>
          @if (s.balance > 0 && auth.can('Sales', 'Create')) {
            <button class="btn btn-secondary" (click)="paying.set(true)"><svg [lucideIcon]="icons.dollar" aria-hidden="true"></svg>Registrar pago</button>
          }
          <button class="btn btn-primary" (click)="closed.emit()">Cerrar</button>
        </ng-container>
      </nx-modal>
      @if (paying()) {
        <nx-sale-payment-dialog [saleId]="s.id" [invoice]="s.invoice" [balance]="s.balance" (closed)="paying.set(false)" (saved)="paying.set(false); sale.reload(); changed.emit()" />
      }
    } @else if (sale.error()) {
      <nx-modal title="Factura" (closed)="closed.emit()"><nx-load-error message="No pudimos cargar la factura." /></nx-modal>
    } @else {
      <nx-modal title="Factura" (closed)="closed.emit()"><nx-loading /></nx-modal>
    }
  `,
})
export class SaleDetailDialog {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(SalesApi);
  protected readonly icons = ICONS;
  protected readonly payStatus = SALE_PAYMENT_STATUS;
  protected readonly delivery = SALE_DELIVERY;
  readonly saleId = input.required<string>();
  readonly closed = output();
  readonly changed = output();
  protected readonly paying = signal(false);
  protected readonly sale = rxResource({ params: () => this.saleId(), stream: ({ params }) => this.api.get(params) });
}
