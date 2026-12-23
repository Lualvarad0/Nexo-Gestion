import { ResponsiveTable } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { SALE_PAYMENT_STATUS } from '../../shared/labels';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { SaleDetailDialog, SalePaymentDialog } from './sale-dialogs';
import type { Sale } from '../../interfaces/sales';
import { SalesApi } from '../../api/sales';

@Component({
  selector: 'nx-collections-page',
  imports: [ResponsiveTable, PageHeader, EmptyState, Loading, LoadError, StatusBadge, SalePaymentDialog, SaleDetailDialog, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Pagos y abonos" subtitle="Pagos completos, abonos y saldos por factura" [icon]="icons.dollar" />
    @if (data.isLoading() && !data.hasValue()) {
      <nx-loading />
    } @else if (data.error()) {
      <nx-load-error message="No pudimos cargar los cobros." />
    } @else if (data.value(); as d) {
      <div class="mb-4 grid grid-cols-3 gap-4 max-md:grid-cols-1">
        <div class="card p-3.5"><div class="small muted">Cobrado este mes</div><b class="text-xl">{{ d.collectedThisMonth | currency: 'USD' }}</b></div>
        <div class="card p-3.5"><div class="small muted">Saldo por cobrar</div><b class="text-xl">{{ d.balance | currency: 'USD' }}</b></div>
        <div class="card p-3.5"><div class="small muted">Vencido</div><b class="text-xl" [class.text-err]="d.overdue > 0">{{ d.overdue | currency: 'USD' }}</b></div>
      </div>
      <div class="grid grid-cols-2 gap-4 max-lg:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Facturas con saldo</h3></div>
          @if (d.debts.length) {
            <div class="table-wrap border-0">
              <table nxResponsiveTable="Cobros" class="data">
                <tbody>
                  @for (s of d.debts; track s.id) {
                    <tr>
                      <td data-rt="titulo" data-rt-icon="receipt"><button class="mono small font-semibold text-brand-hover hover:underline" (click)="detail.set(s.id)">{{ s.invoice }}</button><span class="sub">{{ s.customer }}</span></td>
                      <td data-rt="secundario" class="small whitespace-nowrap">Vence {{ s.dueOn | date: 'dd/MM/yyyy' : 'UTC' }}</td>
                      <td data-rt="importe" class="num">{{ s.balance | currency: 'USD' }}</td>
                      <td data-rt="estado"><nx-status [look]="status[s.paymentStatus]" /></td>
                      <td data-rt="accion">
                        @if (auth.can('Sales', 'Create')) {
                          <button class="btn btn-sm btn-secondary" (click)="paying.set(s)">Registrar pago</button>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          } @else {
            <nx-empty [icon]="icons.ok" title="Sin saldos" text="Todas las facturas están pagadas." />
          }
        </section>
        <section class="card">
          <div class="card-hd"><h3>Pagos recibidos</h3></div>
          @if (d.payments.length) {
            <div class="table-wrap border-0">
              <table nxResponsiveTable="Cobros" class="data">
                <tbody>
                  @for (p of d.payments.slice(0, 15); track $index) {
                    <tr>
                      <td data-rt="secundario" class="whitespace-nowrap">{{ p.at | date: 'dd/MM/yyyy HH:mm' }}</td>
                      <td data-rt="titulo" data-rt-icon="receipt">{{ p.customer }}<span class="sub mono">{{ p.invoice }}</span></td>
                      <td data-rt="dato" data-rt-icon="clock">{{ p.method }}<span class="sub">{{ p.kind }}</span></td>
                      <td data-rt="importe" class="num"><b>{{ p.amount | currency: 'USD' }}</b></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          } @else {
            <nx-empty [icon]="icons.dollar" title="Aún no hay pagos" />
          }
        </section>
      </div>
    }
    @if (paying(); as s) {
      <nx-sale-payment-dialog [saleId]="s.id" [invoice]="s.invoice" [balance]="s.balance" (closed)="paying.set(null)" (saved)="paying.set(null); data.reload()" />
    }
    @if (detail(); as id) {
      <nx-sale-detail-dialog [saleId]="id" (closed)="detail.set(null)" (changed)="data.reload()" />
    }
  `,
})
export class CollectionsPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(SalesApi);
  protected readonly icons = ICONS;
  protected readonly status = SALE_PAYMENT_STATUS;
  protected readonly data = rxResource({ stream: () => this.api.collections() });
  protected readonly paying = signal<Sale | null>(null);
  protected readonly detail = signal<string | null>(null);
}
