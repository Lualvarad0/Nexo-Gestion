import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { PURCHASE_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { parseSerials } from '../../shared/serials';
import type { PurchaseOrder } from '../../interfaces/purchasing';
import { PurchasingApi } from '../../api/purchasing';
import { DateField } from '../../shared/date';

interface DraftLine {
  productId: string;
  quantity: number;
  unitCost: number | null;
}

interface ReceiveLine {
  productId: string;
  name: string;
  tracksSerial: boolean;
  pending: number;
  quantity: number;
  serials: string;
}

function messageOf(e: unknown): string {
  const err = e as ApiError;
  return [err.message, ...Object.values(err.errors ?? {}).map((v) => v[0])].join(' ');
}

@Component({
  selector: 'nx-purchase-orders-page',
  imports: [DateField, MobileFilters, ResponsiveTable, PageHeader, EmptyState, Loading, LoadError, StatusBadge, Modal, FormsModule, LucideDynamicIcon, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Órdenes de compra" subtitle="Lo que se pide a proveedores y lo que falta recibir" [icon]="icons.file">
      @if (auth.can('Purchases', 'Create')) {
        <button class="btn btn-primary" (click)="openCreate('')"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Nueva orden de compra</button>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <div class="field">
        <label for="os">Estado</label>
        <select id="os" class="input" [ngModel]="status()" (ngModelChange)="status.set($event)">
          <option value="">Todos</option>
          @for (k of statusKeys; track k) {
            <option [value]="k">{{ statuses[k].label }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="op">Proveedor</label>
        <select id="op" class="input" [ngModel]="supplierId()" (ngModelChange)="supplierId.set($event)">
          <option value="">Todos</option>
          @for (s of suppliers.value(); track s.id) {
            <option [value]="s.id">{{ s.name }}</option>
          }
        </select>
      </div>
    </div>
    @if (orders.isLoading() && !orders.hasValue()) {
      <nx-loading />
    } @else if (orders.error()) {
      <nx-load-error message="No pudimos cargar las órdenes de compra." />
    } @else if (orders.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Órdenes de compra" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Orden</th><th data-rt="secundario">Proveedor</th><th data-rt="dato" data-rt-icon="pin">Destino</th><th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="dato">Entrega esperada</th><th data-rt="importe" class="num">Total</th><th data-rt="estado">Estado</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
          <tbody>
            @for (o of orders.value(); track o.id) {
              <tr>
                <td data-label="Orden">
                  <button class="mono inline-flex items-center gap-1 font-semibold text-brand-hover hover:underline" (click)="toggle(o.id)" [attr.aria-expanded]="expanded() === o.id">{{ o.code }}</button>
                </td>
                <td data-label="Proveedor"><b>{{ o.supplier }}</b></td>
                <td data-label="Destino">{{ o.location }}</td>
                <td data-label="Fecha" class="whitespace-nowrap">{{ o.createdAt | date: 'dd/MM/yyyy' }}</td>
                <td data-label="Entrega" class="whitespace-nowrap">{{ o.expectedOn ? (o.expectedOn | date: 'dd/MM/yyyy' : 'UTC') : '—' }}</td>
                <td data-label="Total" class="num">{{ o.total | currency: 'USD' }}</td>
                <td data-label="Estado"><nx-status [look]="statuses[o.status]" /></td>
                <td data-label="Acciones">
                  <div class="flex flex-wrap gap-1">
                    @if (o.status === 'Draft' && auth.can('Purchases', 'Edit')) {
                      <button class="btn btn-sm btn-secondary" [disabled]="busy()" (click)="run(api.send(o.id), 'Orden ' + o.code + ' enviada al proveedor.')">Enviar</button>
                    }
                    @if ((o.status === 'Sent' || o.status === 'PartiallyReceived') && auth.can('Purchases', 'Edit')) {
                      <button class="btn btn-sm btn-primary" (click)="openReceive(o)">Registrar recepción</button>
                    }
                    @if ((o.status === 'Draft' || o.status === 'Sent') && auth.can('Purchases', 'Edit')) {
                      <button class="btn btn-sm btn-ghost" (click)="cancelling.set(o)">Cancelar</button>
                    }
                  </div>
                </td>
              </tr>
              @if (expanded() === o.id) {
                <tr class="bg-muted/40">
                  <td colspan="8">
                    <table nxResponsiveTable="Detalle de compra" class="data">
                      <thead><tr><th data-rt="titulo" data-rt-icon="package">Producto</th><th data-rt="dato" class="num">Pedido</th><th data-rt="dato" class="num">Recibido</th><th data-rt="dato" class="num">Pendiente</th><th data-rt="importe" class="num">Costo unitario</th></tr></thead>
                      <tbody>
                        @for (l of o.lines; track l.productId) {
                          <tr><td>{{ l.name }} <span class="small muted mono">{{ l.code }}</span></td><td class="num">{{ l.quantity }}</td><td class="num">{{ l.received }}</td><td class="num">{{ l.pending }}</td><td class="num">{{ l.unitCost | currency: 'USD' }}</td></tr>
                        }
                      </tbody>
                    </table>
                    @if (o.notes) {
                      <p class="small muted mt-2 mb-0">Notas: {{ o.notes }}</p>
                    }
                  </td>
                </tr>
              }
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card"><nx-empty [icon]="icons.file" title="No hay órdenes con estos filtros" /></div>
    }

    @if (creating()) {
      <nx-modal title="Nueva orden de compra" subtitle="Los productos llegan a la ubicación de destino al registrar la recepción" [wide]="true" (closed)="creating.set(false)">
        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        @if (lookups.value(); as opt) {
          <div class="form-grid">
            <div class="field">
              <label for="no1">Proveedor <span class="req">*</span></label>
              <select id="no1" class="input" [(ngModel)]="draft.supplierId">
                <option value="" disabled>Elige un proveedor</option>
                @for (s of suppliers.value(); track s.id) {
                  <option [value]="s.id">{{ s.name }}</option>
                }
              </select>
            </div>
            <div class="field">
              <label for="no2">Ubicación de destino <span class="req">*</span></label>
              <select id="no2" class="input" [(ngModel)]="draft.locationId">
                <option value="">Elige una ubicación</option>
                @for (l of draftLocations(); track l.id) {
                  <option [value]="l.id">{{ l.name }} · {{ l.branchName }}</option>
                }
              </select>
            </div>
            <div class="field"><label for="no3">Entrega esperada</label><nx-date-field inputId="no3" rule="entrega" [(ngModel)]="draft.expectedOn" /></div>
            <div class="field"><label for="no4">Notas</label><input id="no4" class="input" [(ngModel)]="draft.notes" /></div>
          </div>
          <div class="table-wrap mt-4">
            <table nxResponsiveTable="Órdenes de compra" class="data">
              <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Producto</th><th data-rt="dato" class="num w-28">Cantidad</th><th data-rt="dato" data-rt-icon="dollar" class="num w-36">Costo unitario</th><th data-rt="accion" class="w-12"><span class="sr-only">Quitar</span></th></tr></thead>
              <tbody>
                @for (l of draftLines(); track $index; let i = $index) {
                  <tr>
                    <td>
                      <label class="sr-only" [for]="'nl' + i">Producto</label>
                      <select [id]="'nl' + i" class="input" [(ngModel)]="l.productId">
                        <option value="" disabled>Elige un producto</option>
                        @for (p of opt.products; track p.id) {
                          <option [value]="p.id">{{ p.name }} · {{ p.code }}</option>
                        }
                      </select>
                    </td>
                    <td><label class="sr-only" [for]="'nq' + i">Cantidad</label><input [id]="'nq' + i" class="input num" type="number" min="1" [(ngModel)]="l.quantity" /></td>
                    <td><label class="sr-only" [for]="'nc' + i">Costo unitario</label><input [id]="'nc' + i" class="input num" type="number" min="0" step="0.01" [placeholder]="costOf(l.productId)" [(ngModel)]="l.unitCost" /></td>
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
          <div class="mt-2.5 flex flex-wrap items-center gap-2">
            <button class="btn btn-sm btn-secondary" (click)="addLine()"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Agregar producto</button>
            <span class="small muted ml-auto">Total estimado: <b>{{ draftTotal() | currency: 'USD' }}</b></span>
          </div>
        } @else {
          <nx-loading />
        }
        <ng-container footer>
          <button class="btn btn-secondary" (click)="creating.set(false)">Cancelar</button>
          <button class="btn btn-secondary" [disabled]="busy() || !draft.supplierId || (!!producto() && !draft.locationId)" (click)="create(false)">Guardar borrador</button>
          @if (!producto()) {
            <button class="btn btn-primary" [disabled]="busy() || !draft.supplierId" (click)="create(true)"><svg [lucideIcon]="icons.send" aria-hidden="true"></svg>Crear y enviar</button>
          }
        </ng-container>
      </nx-modal>
    }

    @if (receiving(); as o) {
      <nx-modal [title]="'Recepción de ' + o.code" [subtitle]="o.supplier + ' · suma stock en la ubicación elegida'" [wide]="true" (closed)="receiving.set(null)">
        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        <div class="form-grid">
          <div class="field">
            <label for="rc1">Ubicación de ingreso</label>
            <select id="rc1" class="input" [(ngModel)]="receiveLocationId">
              @for (l of lookups.value()?.locations; track l.id) {
                <option [value]="l.id">{{ l.name }} · {{ l.branchName }}</option>
              }
            </select>
          </div>
          <div class="field"><label for="rc2">Guía o factura del proveedor</label><input id="rc2" class="input" placeholder="Opcional" [(ngModel)]="receiveDocument" /></div>
        </div>
        <div class="table-wrap mt-4">
          <table nxResponsiveTable="Órdenes de compra" class="data">
            <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Producto</th><th data-rt="dato" class="num">Pendiente</th><th data-rt="dato" class="num w-28">Recibido ahora</th><th data-rt="bloque">Series</th></tr></thead>
            <tbody>
              @for (l of receiveLines(); track l.productId; let i = $index) {
                <tr>
                  <td>{{ l.name }}</td>
                  <td class="num">{{ l.pending }}</td>
                  <td><label class="sr-only" [for]="'rq' + i">Cantidad recibida de {{ l.name }}</label><input [id]="'rq' + i" class="input num" type="number" min="0" [max]="l.pending" [(ngModel)]="l.quantity" /></td>
                  <td>
                    @if (l.tracksSerial) {
                      <label class="sr-only" [for]="'rs' + i">Series de {{ l.name }}</label>
                      <input [id]="'rs' + i" class="input mono" placeholder="Separadas por coma" [(ngModel)]="l.serials" />
                    } @else {
                      <span class="small muted">No aplica</span>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="receiving.set(null)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="busy()" (click)="receive(o)"><svg [lucideIcon]="icons.check" aria-hidden="true"></svg>Registrar recepción</button>
        </ng-container>
      </nx-modal>
    }

    @if (cancelling(); as o) {
      <nx-modal [title]="'Cancelar ' + o.code" (closed)="cancelling.set(null)">
        <p class="m-0">La orden a <b>{{ o.supplier }}</b> por {{ o.total | currency: 'USD' }} quedará cancelada y no se podrá recibir.</p>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="cancelling.set(null)">Volver</button>
          <button class="btn btn-danger" [disabled]="busy()" (click)="cancel(o)">Cancelar orden</button>
        </ng-container>
      </nx-modal>
    }
  `,
})
export class PurchaseOrdersPage implements OnInit {
  protected readonly auth = inject(AuthStore);
  protected readonly api = inject(PurchasingApi);
  private readonly inventory = inject(StockApi);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly statuses = PURCHASE_STATUS;
  protected readonly statusKeys = Object.keys(PURCHASE_STATUS) as (keyof typeof PURCHASE_STATUS)[];

  /** ?nueva=<proveedor> abre el formulario de creación (desde Proveedores o el resumen). */
  readonly nueva = input<string>();
  readonly producto = input<string>();
  readonly cantidad = input<string>();
  readonly sucursalId = input<string>();
  readonly borrador = input<string>();

  protected readonly draftLocations = computed(() => {
    const locations = this.lookups.hasValue() ? this.lookups.value().locations : [];
    if (!this.producto()) return locations;
    return locations.filter(location =>
      (!this.sucursalId() || location.branchId === this.sucursalId()) &&
      (location.type === 'Warehouse' || location.type === 'Store' || location.type === 'Premises' || location.type === 'Other'));
  });

  protected readonly status = signal('');
  protected readonly supplierId = signal('');
  protected readonly expanded = signal<string | null>(null);
  protected readonly suppliers = rxResource({ stream: () => this.api.suppliers() });
  protected readonly lookups = rxResource({ stream: () => this.inventory.lookups() });
  protected readonly orders = rxResource({
    params: () => ({ s: this.status(), p: this.supplierId() }),
    stream: ({ params }) => this.api.orders(params.s || undefined, params.p || undefined),
  });

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly creating = signal(false);
  protected readonly receiving = signal<PurchaseOrder | null>(null);
  protected readonly cancelling = signal<PurchaseOrder | null>(null);
  protected readonly draftLines = signal<DraftLine[]>([]);
  protected readonly receiveLines = signal<ReceiveLine[]>([]);
  protected draft = { supplierId: '', locationId: '', expectedOn: '', notes: '' };
  protected receiveLocationId = '';
  protected receiveDocument = '';

  ngOnInit(): void {
    if (this.borrador()) {
      this.status.set('Draft');
      this.expanded.set(this.borrador() ?? null);
    }
    const n = this.nueva();
    if (!n || !this.auth.can('Purchases', 'Create')) return;
    this.openCreate(n === '1' ? '' : n);
    const productId = this.producto();
    if (productId) {
      const requested = Number(this.cantidad());
      const quantity = Number.isSafeInteger(requested) && requested > 0 ? requested : 1;
      this.draftLines.set([{ productId, quantity, unitCost: null }]);
      this.draft.notes = 'Reposición por stock bajo';
    }
  }

  protected toggle(id: string): void {
    this.expanded.update((x) => (x === id ? null : id));
  }

  protected openCreate(supplierId: string): void {
    this.error.set(null);
    this.draft = { supplierId, locationId: this.producto() ? '' : this.draftLocations()[0]?.id ?? '', expectedOn: '', notes: '' };
    this.draftLines.set([{ productId: '', quantity: 1, unitCost: null }]);
    this.creating.set(true);
  }

  protected addLine(): void {
    this.draftLines.update((l) => [...l, { productId: '', quantity: 1, unitCost: null }]);
  }

  protected removeLine(i: number): void {
    this.draftLines.update((l) => l.filter((_, x) => x !== i));
  }

  protected costOf(productId: string): string {
    const p = this.lookups.value()?.products.find((x) => x.id === productId);
    return p ? p.cost.toFixed(2) : '';
  }

  // Método (no computed): las líneas se editan en sitio con ngModel.
  protected draftTotal(): number {
    const products = this.lookups.value()?.products ?? [];
    return this.draftLines().reduce((sum, l) => {
      const cost = l.unitCost ?? products.find((p) => p.id === l.productId)?.cost ?? 0;
      return sum + (Number(l.quantity) || 0) * Number(cost);
    }, 0);
  }

  protected async create(send: boolean): Promise<void> {
    const lines = this.draftLines().filter((l) => l.productId);
    if (!lines.length) {
      this.error.set('Agrega al menos un producto.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const id = await firstValueFrom(
        this.api.createOrder({
          supplierId: this.draft.supplierId,
          locationId: this.draft.locationId || (this.producto() ? '' : this.draftLocations()[0]?.id ?? ''),
          expectedOn: this.draft.expectedOn || null,
          notes: this.draft.notes.trim() || null,
          send,
          lines: lines.map((l) => ({ productId: l.productId, quantity: Number(l.quantity), unitCost: l.unitCost === null || l.unitCost === undefined || `${l.unitCost}` === '' ? null : Number(l.unitCost) })),
        }),
      );
      this.toaster.show(send ? 'Orden creada y enviada al proveedor.' : 'Orden guardada como borrador.');
      this.creating.set(false);
      if (this.producto()) {
        this.status.set('Draft');
        this.expanded.set(id);
        await this.router.navigate(['/app/compras/ordenes'], { queryParams: { borrador: id }, replaceUrl: true });
      }
      this.orders.reload();
      this.suppliers.reload();
    } catch (e) {
      this.error.set(messageOf(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected openReceive(o: PurchaseOrder): void {
    this.error.set(null);
    this.receiveLocationId = o.locationId;
    this.receiveDocument = '';
    this.receiveLines.set(
      o.lines
        .filter((l) => l.pending > 0)
        .map((l) => ({ productId: l.productId, name: l.name, tracksSerial: l.tracksSerial, pending: l.pending, quantity: l.pending, serials: '' })),
    );
    this.receiving.set(o);
  }

  protected async receive(o: PurchaseOrder): Promise<void> {
    const lines = this.receiveLines()
      .filter((l) => Number(l.quantity) > 0)
      .map((l) => ({ productId: l.productId, quantity: Number(l.quantity), serials: l.tracksSerial ? parseSerials(l.serials) : [] }));
    if (!lines.length) {
      this.error.set('Indica la cantidad recibida de al menos un producto.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.receive(o.id, { locationId: this.receiveLocationId, document: this.receiveDocument.trim() || null, lines }));
      this.toaster.show(`Recepción registrada: ${lines.reduce((a, l) => a + l.quantity, 0)} unidades sumadas al stock.`);
      this.receiving.set(null);
      this.orders.reload();
    } catch (e) {
      this.error.set(messageOf(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async cancel(o: PurchaseOrder): Promise<void> {
    await this.run(this.api.cancel(o.id), `Orden ${o.code} cancelada.`);
    this.cancelling.set(null);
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
