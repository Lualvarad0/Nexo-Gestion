import { ResponsiveTable, MobileFilters, ListSearch } from '../../shared/responsive';
import { ChangeDetectionStrategy, Component, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { STOCK_STATUS } from '../../shared/labels';
import type { StockStatusKey, StockRow } from '../../interfaces/stock';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { MoveDialog } from './move-dialog';

@Component({
  selector: 'nx-stock-list-page',
  imports: [ResponsiveTable, MobileFilters, ListSearch, PageHeader, StatusBadge, EmptyState, Loading, LoadError, MoveDialog, FormsModule, RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Existencias" subtitle="Stock por producto y ubicación, al día" [icon]="icons.list">
      @if (auth.can('Inventory', 'Create')) {
        <button class="btn btn-secondary" (click)="move.set({ kind: 'exit' })"><svg [lucideIcon]="icons.logout" aria-hidden="true"></svg>Registrar salida</button>
      }
      @if (auth.can('Inventory', 'Edit')) {
        <button class="btn btn-secondary" (click)="move.set({ kind: 'transfer' })"><svg [lucideIcon]="icons.truck" aria-hidden="true"></svg>Trasladar</button>
      }
      @if (auth.can('Inventory', 'Create')) {
        <a class="btn btn-primary" routerLink="/app/stock/ingreso"><svg [lucideIcon]="icons.inbox" aria-hidden="true"></svg>Ingresar mercadería</a>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <div class="field min-w-[220px] flex-1" nxListSearch>
        <label for="eq">Buscar</label>
        <input id="eq" class="input" placeholder="Nombre, código o número de serie" [ngModel]="search()" (ngModelChange)="search.set($event)" />
      </div>
      <div class="field">
        <label for="eb">Sucursal</label>
        <select id="eb" class="input" [ngModel]="branch()" (ngModelChange)="branch.set($event); location.set('')">
          <option value="">Todas</option>
          @for (b of branches.value(); track b.id) {
            <option [value]="b.id">{{ b.name }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="el">Ubicación</label>
        <select id="el" class="input" [ngModel]="location()" (ngModelChange)="location.set($event)">
          <option value="">Todas</option>
          @for (b of branches.value(); track b.id) {
            @if (!branch() || branch() === b.id) {
              @for (l of b.locations; track l.id) {
                <option [value]="l.id">{{ l.name }}</option>
              }
            }
          }
        </select>
      </div>
      <div class="field">
        <span class="field-label">Estado</span>
        <div class="chips" role="group" aria-label="Estado de stock">
          <button class="chip" [class.on]="!status()" [attr.aria-pressed]="!status()" (click)="status.set('')">Todos</button>
          @for (s of statuses; track s) {
            <button class="chip" [class.on]="status() === s" [attr.aria-pressed]="status() === s" (click)="status.set(s)">{{ look[s].label }}</button>
          }
        </div>
      </div>
    </div>
    @if (rows.isLoading() && !rows.hasValue()) {
      <nx-loading />
    } @else if (rows.error()) {
      <nx-load-error message="No pudimos cargar las existencias."><button class="btn btn-sm btn-secondary" (click)="rows.reload()">Reintentar</button></nx-load-error>
    } @else if (rows.value()?.length) {
      <p class="small muted mt-0">{{ rows.value()!.length }} líneas</p>
      <div class="table-wrap">
        <table nxResponsiveTable="Stock" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="package">Producto</th><th data-rt="secundario">Ubicación</th><th data-rt="dato" data-rt-icon="box" class="num">Disponible</th><th data-rt="dato" class="num">Mínimo</th><th data-rt="dato" data-rt-icon="key">Series</th><th data-rt="estado">Estado</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
          <tbody>
            @for (r of rows.value(); track r.productId + r.locationId) {
              <tr>
                <td data-label="Producto"><span><a [routerLink]="['/app/inventario/catalogo', r.productId]"><b>{{ r.name }}</b></a><span class="sub mono">{{ r.code }} · {{ r.category }}</span></span></td>
                <td data-label="Ubicación"><span>{{ r.locationName }}<span class="sub">{{ r.branchName }}</span></span></td>
                <td data-label="Disponible" class="num"><b>{{ r.quantity }}</b></td>
                <td data-label="Mínimo" class="num">{{ r.minStock }}</td>
                <td data-label="Series">{{ r.tracksSerial ? r.serials + ' registradas' : 'No aplica' }}</td>
                <td data-label="Estado"><nx-status [look]="look[r.status]" /></td>
                <td data-label="Acciones">
                  @if (auth.can('Inventory', 'Edit') && r.quantity > 0) {
                    <button class="btn btn-sm btn-ghost" (click)="transfer(r)">Trasladar</button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card"><nx-empty [icon]="icons.search" title="No encontramos productos" text="No hay coincidencias con estos filtros o el número de serie." /></div>
    }
    @if (move(); as m) {
      <nx-move-dialog [kind]="m.kind" [productId]="m.productId" [locationId]="m.locationId" (closed)="move.set(null)" (done)="move.set(null); rows.reload()" />
    }
  `,
})
export class StockListPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(StockApi);
  protected readonly icons = ICONS;
  protected readonly look = STOCK_STATUS;
  protected readonly statuses = Object.keys(STOCK_STATUS) as StockStatusKey[];

  readonly ubicacion = input<string>();
  readonly estado = input<string>();
  protected readonly search = signal('');
  protected readonly branch = signal('');
  protected readonly location = linkedSignal(() => this.ubicacion() ?? '');
  protected readonly status = linkedSignal(() => this.estado() ?? '');
  protected readonly move = signal<{ kind: 'exit' | 'transfer'; productId?: string; locationId?: string } | null>(null);

  protected readonly branches = rxResource({ stream: () => this.api.branches() });
  protected readonly rows = rxResource({
    params: () => ({ search: this.search(), branchId: this.branch(), locationId: this.location(), status: this.status() }),
    stream: ({ params }) => this.api.stock(params),
  });

  protected transfer(r: StockRow): void {
    this.move.set({ kind: 'transfer', productId: r.productId, locationId: r.locationId });
  }
}
