import { ResponsiveTable } from '../../shared/responsive';
import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { ICONS } from '../../shared/icons';
import { ENTRY_ORIGINS } from '../../shared/labels';
import { LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { parseSerials } from '../../shared/serials';

interface Line {
  productId: string;
  quantity: number;
  unitCost: number | null;
  serials: string;
}

@Component({
  selector: 'nx-stock-entry-page',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Ingresar mercadería" subtitle="Suma stock en la ubicación elegida" [icon]="icons.inbox" />
    @if (options.isLoading()) {
      <nx-loading />
    } @else if (options.error()) {
      <nx-load-error message="No pudimos cargar los productos y ubicaciones." />
    } @else if (options.value(); as opt) {
      <div class="card">
        <div class="card-bd">
          @if (error(); as e) {
            <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
          }
          <div class="grid grid-cols-3 gap-4 max-md:grid-cols-1">
            <div class="field">
              <label for="ig1">Ubicación de ingreso</label>
              <select id="ig1" class="input" [(ngModel)]="locationId">
                @for (l of opt.locations; track l.id) {
                  <option [value]="l.id">{{ l.name }} · {{ l.branchName }}</option>
                }
              </select>
            </div>
            <div class="field">
              <label for="ig2">Origen</label>
              <select id="ig2" class="input" [(ngModel)]="origin">
                @for (o of origins; track o) {
                  <option [value]="o">{{ o }}</option>
                }
              </select>
              <span class="small muted">Las recepciones de órdenes de compra se registran desde Compras.</span>
            </div>
            <div class="field">
              <label for="ig3">Documento o factura</label>
              <input id="ig3" class="input" placeholder="Opcional" [(ngModel)]="document" />
            </div>
          </div>
          <hr class="my-4 border-line" />
          <div class="table-wrap">
            <table nxResponsiveTable="Ingreso de stock" class="data">
              <thead><tr><th data-rt="titulo" data-rt-icon="package">Producto</th><th data-rt="dato" class="num w-28">Cantidad</th><th data-rt="dato" data-rt-icon="dollar" class="num w-36">Costo unitario</th><th data-rt="bloque">Series</th><th data-rt="accion" class="w-12"><span class="sr-only">Quitar</span></th></tr></thead>
              <tbody>
                @for (l of lines(); track $index; let i = $index) {
                  @let p = product(l.productId);
                  <tr>
                    <td>
                      <label class="sr-only" [for]="'lp' + i">Producto</label>
                      <select [id]="'lp' + i" class="input" [(ngModel)]="l.productId">
                        @for (x of opt.products; track x.id) {
                          <option [value]="x.id">{{ x.name }} · {{ x.code }}</option>
                        }
                      </select>
                    </td>
                    <td><label class="sr-only" [for]="'lq' + i">Cantidad</label><input [id]="'lq' + i" class="input num" type="number" min="1" [(ngModel)]="l.quantity" /></td>
                    <td><label class="sr-only" [for]="'lc' + i">Costo</label><input [id]="'lc' + i" class="input num" type="number" min="0" step="0.01" [placeholder]="(p?.cost | currency) ?? ''" [(ngModel)]="l.unitCost" /></td>
                    <td>
                      @if (p?.tracksSerial) {
                        <label class="sr-only" [for]="'ls' + i">Series</label>
                        <input [id]="'ls' + i" class="input mono" placeholder="Separadas por coma" [(ngModel)]="l.serials" />
                      } @else {
                        <span class="small muted">No aplica</span>
                      }
                    </td>
                    <td>
                      @if (lines().length > 1) {
                        <button class="icon-btn size-8!" (click)="remove(i)" aria-label="Quitar producto"><svg [lucideIcon]="icons.close" aria-hidden="true"></svg></button>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <button class="btn btn-sm btn-secondary mt-2.5" (click)="add()"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Agregar producto</button>
        </div>
        <div class="flex flex-wrap items-center justify-end gap-2 border-t border-line px-5 py-3.5">
          <span class="small muted mr-auto">{{ totalUnits() }} unidades a {{ locationName() }}</span>
          <a class="btn btn-secondary" routerLink="/app/stock/resumen">Cancelar</a>
          <button class="btn btn-primary" [disabled]="busy()" (click)="save()"><svg [lucideIcon]="icons.check" aria-hidden="true"></svg>Registrar ingreso</button>
        </div>
      </div>
    }
  `,
})
export class StockEntryPage implements OnInit {
  private readonly api = inject(StockApi);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly origins = ENTRY_ORIGINS;

  readonly producto = input<string>();
  readonly cantidad = input<string>();
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly lines = signal<Line[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected locationId = '';
  protected origin = ENTRY_ORIGINS[0];
  protected document = '';

  // Método (no computed): las líneas se editan en sitio con ngModel y la señal no cambia de referencia.
  protected totalUnits(): number {
    return this.lines().reduce((a, l) => a + (Number(l.quantity) || 0), 0);
  }

  ngOnInit(): void {
    this.lines.set([{ productId: this.producto() ?? '', quantity: Number(this.cantidad()) || 1, unitCost: null, serials: '' }]);
  }

  protected product(id: string) {
    return this.options.value()?.products.find((p) => p.id === id);
  }

  protected locationName(): string {
    const opt = this.options.value();
    return opt?.locations.find((l) => l.id === (this.locationId || opt.locations[0]?.id))?.name ?? '';
  }

  protected add(): void {
    this.lines.update((l) => [...l, { productId: '', quantity: 1, unitCost: null, serials: '' }]);
  }

  protected remove(index: number): void {
    this.lines.update((l) => l.filter((_, i) => i !== index));
  }

  protected async save(): Promise<void> {
    const opt = this.options.value();
    const locationId = this.locationId || opt?.locations[0]?.id || '';
    const lines = this.lines().filter((l) => l.productId && Number(l.quantity) > 0);
    if (!lines.length) {
      this.error.set('Agrega al menos un producto con cantidad.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(
        this.api.entry({
          locationId,
          origin: this.origin,
          document: this.document || null,
          lines: lines.map((l) => ({ productId: l.productId, quantity: Number(l.quantity), unitCost: l.unitCost === null || (l.unitCost as unknown) === '' ? null : Number(l.unitCost), serials: parseSerials(l.serials) })),
        }),
        { defaultValue: undefined },
      );
      this.toaster.show(`${this.totalUnits()} unidades ingresadas en ${this.locationName()}.`);
      await this.router.navigate(['/app/stock/existencias'], { queryParams: { ubicacion: locationId } });
    } catch (e) {
      this.error.set((e as ApiError).message);
    } finally {
      this.busy.set(false);
    }
  }
}
