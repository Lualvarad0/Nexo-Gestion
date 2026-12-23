import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { MOVEMENT_TYPE } from '../../shared/labels';
import type { MovementTypeKey } from '../../interfaces/stock';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { MoveDialog } from './move-dialog';

/** Kardex de movimientos. Con «transfers» muestra solo traslados (sección Traslados). */
@Component({
  selector: 'nx-movements-page',
  imports: [ResponsiveTable, MobileFilters, PageHeader, StatusBadge, EmptyState, Loading, LoadError, MoveDialog, FormsModule, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header [title]="transfers() ? 'Traslados' : 'Movimientos'"
      [subtitle]="transfers() ? 'Entre bodegas, tiendas y sucursales' : 'Cada movimiento registra usuario, fecha, origen, destino, motivo y producto'"
      [icon]="transfers() ? icons.truck : icons.history">
      @if (auth.can('Inventory', 'Edit')) {
        <button class="btn btn-primary" (click)="dialog.set('transfer')"><svg [lucideIcon]="icons.truck" aria-hidden="true"></svg>Nuevo traslado</button>
      }
    </nx-page-header>
    @if (transfers()) {
      <div class="alert alert-info"><svg [lucideIcon]="icons.info" aria-hidden="true"></svg><div>El traslado descuenta la ubicación de origen y suma en el destino en el mismo momento. Queda en el historial de cada producto.</div></div>
    } @else {
      <div nxMobileFilters class="filters">
        <div class="field">
          <label for="mt">Tipo</label>
          <select id="mt" class="input" [ngModel]="type()" (ngModelChange)="type.set($event)">
            <option value="">Todos</option>
            @for (t of types; track t) {
              <option [value]="t">{{ look[t].label }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="mp">Producto</label>
          <select id="mp" class="input" [ngModel]="product()" (ngModelChange)="product.set($event)">
            <option value="">Todos</option>
            @for (p of options.value()?.products; track p.id) {
              <option [value]="p.id">{{ p.name }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="ml">Ubicación</label>
          <select id="ml" class="input" [ngModel]="location()" (ngModelChange)="location.set($event)">
            <option value="">Todas</option>
            @for (l of options.value()?.locations; track l.id) {
              <option [value]="l.id">{{ l.name }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="mu">Usuario</label>
          <select id="mu" class="input" [ngModel]="person()" (ngModelChange)="person.set($event)">
            <option value="">Todos</option>
            @for (p of options.value()?.people; track p.id) {
              <option [value]="p.id">{{ p.name }}</option>
            }
          </select>
        </div>
      </div>
    }
    @if (rows.isLoading() && !rows.hasValue()) {
      <nx-loading />
    } @else if (rows.error()) {
      <nx-load-error message="No pudimos cargar los movimientos." />
    } @else if (rows.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Movimientos" class="data stack">
          <thead><tr><th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="estado">Tipo</th><th data-rt="titulo" data-rt-icon="package">Producto</th><th data-rt="dato" class="num">Cant.</th><th data-rt="secundario">Origen</th><th data-rt="dato" data-rt-icon="pin">Destino</th><th data-rt="dato">Motivo</th><th data-rt="dato">Referencia</th><th data-rt="dato" data-rt-icon="user">Usuario</th></tr></thead>
          <tbody>
            @for (m of rows.value(); track m.id) {
              <tr>
                <td data-label="Fecha" class="whitespace-nowrap">{{ m.at | date: 'dd/MM/yyyy HH:mm' }}</td>
                <td data-label="Tipo"><nx-status [look]="look[m.type]" /></td>
                <td data-label="Producto">{{ m.productName }}</td>
                <td data-label="Cantidad" class="num">{{ m.quantity }}</td>
                <td data-label="Origen">{{ m.from ?? '—' }}</td>
                <td data-label="Destino">{{ m.to ?? '—' }}</td>
                <td data-label="Motivo">{{ m.reason }}</td>
                <td data-label="Referencia" class="small">{{ m.reference ?? '—' }}{{ m.serials.length ? ' · Series: ' + m.serials.join(', ') : '' }}</td>
                <td data-label="Usuario">{{ m.by }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card"><nx-empty [icon]="icons.history" title="Sin movimientos" text="No hay movimientos con estos filtros." /></div>
    }
    @if (dialog(); as kind) {
      <nx-move-dialog [kind]="kind" (closed)="dialog.set(null)" (done)="dialog.set(null); rows.reload()" />
    }
  `,
})
export class MovementsPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(StockApi);
  protected readonly icons = ICONS;
  protected readonly look = MOVEMENT_TYPE;
  protected readonly types = Object.keys(MOVEMENT_TYPE) as MovementTypeKey[];

  readonly transfers = input(false);
  protected readonly type = signal('');
  protected readonly product = signal('');
  protected readonly location = signal('');
  protected readonly person = signal('');
  protected readonly dialog = signal<'transfer' | null>(null);
  protected readonly options = rxResource({ stream: () => this.api.options() });
  private readonly effectiveType = computed(() => (this.transfers() ? 'Transfer' : this.type()));
  protected readonly rows = rxResource({
    params: () => ({ type: this.effectiveType(), productId: this.product(), locationId: this.location(), userId: this.person() }),
    stream: ({ params }) => this.api.movements(params),
  });
}
