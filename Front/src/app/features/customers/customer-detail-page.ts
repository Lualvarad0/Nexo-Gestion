import { ResponsiveTable } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, untracked, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SidebarData } from '../../layout/company/sidebar/sidebar-data';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { customerLocation } from './customer-location';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { COMPANY_SIZE, ORDER_STATUS, PERSON_TYPE, SALE_PAYMENT_STATUS, SEGMENT, SERVICE_STATUS } from '../../shared/labels';
import { SalePaymentDialog } from '../sales/sale-dialogs';
import { VisitCreateDialog } from '../visits/visit-dialogs';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { FollowUpDialog } from './customer-dialogs';
import type { CustomerDetail, FollowUp } from '../../interfaces/customers';
import { CustomersApi } from '../../api/customers';
import { FollowUpTable } from './follow-ups-page';

type Tab = 'summary' | 'purchases' | 'payments' | 'service' | 'followups' | 'notes';

@Component({
  selector: 'nx-customer-detail-page',
  imports: [ResponsiveTable, PageHeader, StatusBadge, EmptyState, Loading, LoadError, FollowUpDialog, FollowUpTable, SalePaymentDialog, VisitCreateDialog, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="btn btn-sm btn-ghost mb-2" routerLink="/app/clientes/directorio"><svg [lucideIcon]="icons.back" aria-hidden="true"></svg>Clientes</a>
    @if (customer.isLoading() && !customer.hasValue()) {
      <nx-loading />
    } @else if (customer.error()) {
      <nx-load-error message="No pudimos cargar el cliente." />
    } @else if (customer.value(); as c) {
      <nx-page-header [title]="c.name" [subtitle]="personLabel[c.personType] + (c.size !== 'None' ? ' · ' + sizeLabel[c.size] : '') + ' · ' + c.relationship" [icon]="icons.user">
        <nx-status [look]="segmentLook[c.segment]" />
        @if (auth.can('Customers', 'Edit')) {
          <button class="btn btn-secondary" [routerLink]="['/app/clientes',c.id,'editar']"><svg [lucideIcon]="icons.edit" aria-hidden="true"></svg>Editar</button>
        }
        @if (auth.can('Visits', 'Create')) {
          <button class="btn btn-secondary" (click)="visiting.set(true)"><svg [lucideIcon]="icons.pin" aria-hidden="true"></svg>Asignar visita</button>
        }
        @if (auth.can('Sales', 'Create')) {
          <a class="btn btn-secondary" routerLink="/app/ventas/nueva" [queryParams]="{ cliente: c.id }"><svg [lucideIcon]="icons.receipt" aria-hidden="true"></svg>Registrar venta</a>
        }
        @if (auth.can('Customers', 'Create')) {
          <button class="btn btn-primary" (click)="followUp.set(true)"><svg [lucideIcon]="icons.clipboard" aria-hidden="true"></svg>Nuevo seguimiento</button>
        }
      </nx-page-header>
      <nav class="tabs" aria-label="Secciones del cliente">
        @for (t of tabs; track t.key) {
          <button [class.on]="tab() === t.key" [attr.aria-current]="tab() === t.key ? 'page' : null" (click)="tab.set(t.key)">{{ t.label }}{{ t.key === 'service' ? ' (' + c.serviceOrders.length + ')' : t.key === 'followups' ? ' (' + c.followUps.length + ')' : '' }}</button>
        }
      </nav>
      @switch (tab()) {
        @case ('summary') {
          <div class="grid grid-cols-2 gap-4 max-lg:grid-cols-1">
            <section class="card">
              <div class="card-hd"><h3>Contacto y dirección</h3></div>
              <div class="card-bd">
                <dl class="dl">
                  <dt>Identificación</dt><dd class="mono">{{ c.idNumber }}</dd>
                  <dt>Contacto</dt><dd>{{ c.contactName ?? '—' }}</dd>
                  <dt>Teléfono</dt><dd>{{ c.phone ?? '—' }}</dd>
                  <dt>Correo</dt><dd>{{ c.email ?? '—' }}</dd>
                  <dt>Dirección</dt><dd>
                    @if (locationFor(c.address, c.city); as place) {
                      <span>{{ place.address }}</span>
                      <a class="btn btn-sm btn-secondary mt-2 w-fit" [href]="place.url" target="_blank" rel="noopener noreferrer">
                        <svg [lucideIcon]="icons.pin" aria-hidden="true"></svg>Abrir en Google Maps
                      </a>
                    } @else { <span>Sin ubicación registrada</span> }
                  </dd>
                  <dt>Cliente desde</dt><dd>{{ c.createdAt | date }}</dd>
                </dl>
              </div>
            </section>
            <section class="card">
              <div class="card-hd"><h3>Clasificaciones comerciales</h3></div>
              <div class="card-bd">
                <dl class="dl">
                  <dt>Tipo de persona</dt><dd>{{ personLabel[c.personType] }}</dd>
                  <dt>Tamaño de empresa</dt><dd>{{ sizeLabel[c.size] }}</dd>
                  <dt>Relación comercial</dt><dd>{{ c.relationship }}</dd>
                  <dt>Segmento</dt><dd><nx-status [look]="segmentLook[c.segment]" /></dd>
                </dl>
                <p class="small muted mb-0">Las compras, pagos y visitas del cliente aparecerán aquí cuando se activen los módulos de Ventas y Visitas.</p>
              </div>
            </section>
          </div>
        }
        @case ('service') {
          <section class="card">
            @if (c.serviceOrders.length) {
              <table nxResponsiveTable="Clientes" class="data stack">
                <thead><tr><th data-rt="titulo" data-rt-icon="user">Orden</th><th data-rt="secundario">Equipo</th><th data-rt="dato">Problema</th><th data-rt="dato" data-rt-icon="calendar">Ingreso</th><th data-rt="estado">Estado</th></tr></thead>
                <tbody>
                  @for (o of c.serviceOrders; track o.id) {
                    <tr>
                      <td data-label="Orden" class="mono">
                        @if (auth.can('Service')) {
                          <a [routerLink]="['/app/servicio/ordenes', o.id]">{{ o.code }}</a>
                        } @else {
                          {{ o.code }}
                        }
                      </td>
                      <td data-label="Equipo">{{ o.device }}</td>
                      <td data-label="Problema">{{ o.issue }}</td>
                      <td data-label="Ingreso">{{ o.receivedAt | date }}</td>
                      <td data-label="Estado"><nx-status [look]="serviceLook[o.status]" /></td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <nx-empty [icon]="icons.wrench" title="Sin equipos ingresados" />
            }
          </section>
        }
        @case ('purchases') {
          <section class="card mb-4">
            <div class="card-hd">
              <h3>Facturas</h3>
              @if (auth.can('Sales', 'Create')) {
                <span class="end"><a class="btn btn-sm btn-primary" routerLink="/app/ventas/nueva" [queryParams]="{ cliente: c.id }">Registrar venta</a></span>
              }
            </div>
            @if (c.sales.length) {
              <div class="table-wrap border-0">
                <table nxResponsiveTable="Clientes" class="data stack">
                  <thead><tr><th data-rt="titulo" data-rt-icon="user">Factura</th><th data-rt="secundario">Fecha</th><th data-rt="dato">Productos</th><th data-rt="importe" class="num">Valor</th><th data-rt="estado">Cobro</th></tr></thead>
                  <tbody>
                    @for (s of c.sales; track s.id) {
                      <tr>
                        <td data-label="Factura" class="mono">{{ s.invoice }}</td>
                        <td data-label="Fecha" class="whitespace-nowrap">{{ s.soldAt | date: 'dd/MM/yyyy' }}</td>
                        <td data-label="Productos">{{ s.items }}</td>
                        <td data-label="Valor" class="num">{{ s.total | currency: 'USD' }}</td>
                        <td data-label="Cobro"><nx-status [look]="saleLook[s.paymentStatus]" /></td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            } @else {
              <nx-empty [icon]="icons.receipt" title="Sin compras registradas" text="Cuando registres una venta para este cliente aparecerá aquí." />
            }
          </section>
          <section class="card">
            <div class="card-hd"><h3>Pedidos</h3></div>
            @if (c.orders.length) {
              <div class="table-wrap border-0">
                <table nxResponsiveTable="Clientes" class="data">
                  <tbody>
                    @for (o of c.orders; track o.id) {
                      <tr><td data-rt="titulo" data-rt-icon="user" class="mono">{{ o.code }}</td><td data-rt="secundario">{{ o.items }}</td><td data-rt="dato" data-rt-icon="clock" class="whitespace-nowrap">Requerido {{ o.requiredOn | date: 'dd/MM/yyyy' : 'UTC' }}</td><td data-rt="estado"><nx-status [look]="orderLook[o.status]" /></td></tr>
                    }
                  </tbody>
                </table>
              </div>
            } @else {
              <nx-empty [icon]="icons.clipboard" title="Sin pedidos" />
            }
          </section>
        }
        @case ('payments') {
          <div class="mb-4 grid grid-cols-3 gap-4 max-md:grid-cols-1">
            <div class="card p-3.5"><div class="small muted">Total comprado</div><b class="text-xl">{{ c.purchased | currency: 'USD' }}</b></div>
            <div class="card p-3.5"><div class="small muted">Pagado</div><b class="text-xl">{{ c.purchased - c.balance | currency: 'USD' }}</b></div>
            <div class="card p-3.5"><div class="small muted">Saldo pendiente</div><b class="text-xl" [class.text-warn]="c.balance > 0">{{ c.balance | currency: 'USD' }}</b></div>
          </div>
          <section class="card">
            <div class="card-hd"><h3>Facturas con saldo</h3></div>
            @if (debts().length) {
              <div class="table-wrap border-0">
                <table nxResponsiveTable="Clientes" class="data">
                  <tbody>
                    @for (s of debts(); track s.id) {
                      <tr>
                        <td data-rt="titulo" data-rt-icon="user" class="mono">{{ s.invoice }}</td><td data-rt="secundario">{{ s.soldAt | date: 'dd/MM/yyyy' }}</td><td data-rt="importe" class="num">{{ s.balance | currency: 'USD' }}</td><td data-rt="estado"><nx-status [look]="saleLook[s.paymentStatus]" /></td>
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
              <nx-empty [icon]="icons.ok" title="Sin saldos pendientes" text="Este cliente está al día." />
            }
          </section>
        }
        @case ('followups') {
          <section class="card">
            <nx-follow-up-table [items]="c.followUps" [showCustomer]="false" [canEdit]="auth.can('Customers', 'Edit')" (complete)="complete($event)" />
          </section>
        }
        @case ('notes') {
          <section class="card max-w-3xl">
            <div class="card-hd"><h3>Notas internas</h3><span class="end small muted">Visibles solo para tu equipo</span></div>
            <div class="card-bd">
              <ul class="timeline">
                @for (n of c.notes; track $index) {
                  <li><div>{{ n.text }}</div><div class="when">{{ n.at | date: 'dd/MM/yyyy HH:mm' }} · {{ n.by }}</div></li>
                } @empty {
                  <li><div class="muted">Aún no hay notas.</div></li>
                }
              </ul>
              @if (auth.can('Customers', 'Edit')) {
                <label class="sr-only" for="cn">Nueva nota</label>
                <textarea id="cn" class="input" placeholder="Escribe una nota visible solo para tu equipo" [(ngModel)]="note"></textarea>
                <button class="btn btn-secondary mt-2" [disabled]="busy() || !note.trim()" (click)="addNote(c.id)">Agregar nota</button>
              }
            </div>
          </section>
        }
      }

      @if (visiting()) {
        <nx-visit-create-dialog [customerId]="c.id" (closed)="visiting.set(false)" (saved)="visiting.set(false)" />
      }
      @if (paying(); as s) {
        <nx-sale-payment-dialog [saleId]="s.id" [invoice]="s.invoice" [balance]="s.balance" (closed)="paying.set(null)" (saved)="paying.set(null); customer.reload()" />
      }
      @if (followUp()) {
        <nx-follow-up-dialog [customerId]="c.id" (closed)="followUp.set(false)" (saved)="followUp.set(false); tab.set('followups'); customer.reload()" />
      }
    }
  `,
})
export class CustomerDetailPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(CustomersApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly locationFor = customerLocation;
  protected readonly personLabel = PERSON_TYPE;
  protected readonly sizeLabel = COMPANY_SIZE;
  protected readonly segmentLook = SEGMENT;
  protected readonly serviceLook = SERVICE_STATUS;
  protected readonly saleLook = SALE_PAYMENT_STATUS;
  protected readonly orderLook = ORDER_STATUS;
  protected readonly tabs: { key: Tab; label: string }[] = [
    { key: 'summary', label: 'Resumen' },
    { key: 'purchases', label: 'Compras y pedidos' },
    { key: 'payments', label: 'Pagos y saldos' },
    { key: 'service', label: 'Servicio técnico' },
    { key: 'followups', label: 'Seguimientos' },
    { key: 'notes', label: 'Notas' },
  ];

  readonly id = input.required<string>();
  protected readonly customer = rxResource({ params: () => this.id(), stream: ({ params }) => this.api.get(params) });
  constructor() {
    const sidebar = inject(SidebarData);
    effect(() => {
      if (!this.customer.hasValue()) return;
      const item = this.customer.value();
      const route = '/app/clientes/directorio/' + this.id();
      untracked(() => sidebar.remember({ route, label: item.name }));
    });
  }
  protected readonly tab = signal<Tab>('summary');

  protected readonly followUp = signal(false);
  protected readonly visiting = signal(false);
  protected readonly paying = signal<CustomerDetail['sales'][number] | null>(null);
  protected readonly debts = computed(() => (this.customer.value()?.sales ?? []).filter((s) => s.balance > 0));
  protected readonly busy = signal(false);
  protected note = '';

  protected async addNote(id: string): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.addNote(id, this.note), { defaultValue: undefined });
      this.note = '';
      this.toaster.show('Nota agregada.');
      this.customer.reload();
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }

  protected async complete(f: FollowUp): Promise<void> {
    try {
      await firstValueFrom(this.api.completeFollowUp(f.id), { defaultValue: undefined });
      this.toaster.show('Seguimiento realizado.');
      this.customer.reload();
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    }
  }
}
