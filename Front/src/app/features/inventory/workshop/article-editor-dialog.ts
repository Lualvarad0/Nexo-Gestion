import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { ItemKind, SaveArticle } from '../../../interfaces/inventory/workshop-contracts';
import { Modal } from '../../../shared/modal';
import { Loading, Toaster } from '../../../shared/ui';
import { ICON_CHOICES, KIND_LABEL, UNIT_OPTIONS, unitName } from './inventory-format';
import { errorText } from './inventory-state';

const EMPTY: SaveArticle = {
  codigo: '', nombre: '', categoria: '', tipo: 'SparePart', unidad: 'Unit', permiteDecimales: false, seCobraPorUnidad: false,
  stockMinimo: 1, costoInicial: null, precioVenta: null, controlaSerie: false, icono: null, proveedor: null, activo: true,
};

/** Alta y edición de un artículo del inventario (repuesto, insumo, producto o herramienta consumible). */
@Component({
  selector: 'nx-article-editor',
  imports: [Modal, FormsModule, Loading],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  template: `
    <nx-modal [title]="articleId() ? 'Editar artículo' : 'Nuevo artículo'" [wide]="true" (closed)="close()">
      @if (loading()) {
        <nx-loading />
      } @else {
        <div class="form-grid">
          <div class="field"><label for="ar-code">Código / SKU</label>
            <input id="ar-code" class="input" [(ngModel)]="form.codigo" autocomplete="off" /></div>
          <div class="field"><label for="ar-name">Nombre</label>
            <input id="ar-name" class="input" [(ngModel)]="form.nombre" /></div>
          <div class="field"><label for="ar-kind">Tipo</label>
            <select id="ar-kind" class="input" [(ngModel)]="form.tipo" (ngModelChange)="onKind($event)">
              @for (k of kinds; track k) { <option [value]="k">{{ kindLabel[k] }}</option> }
            </select></div>
          <div class="field"><label for="ar-cat">Categoría</label>
            <input id="ar-cat" class="input" [(ngModel)]="form.categoria" placeholder="Baterías, Redes, Limpieza…" /></div>
          <div class="field"><label for="ar-unit">Unidad de medida</label>
            <select id="ar-unit" class="input" [(ngModel)]="form.unidad">
              @for (u of units; track u) { <option [value]="u">{{ unitLabel(u) }}</option> }
            </select></div>
          <div class="field"><label for="ar-min">Stock mínimo</label>
            <input id="ar-min" class="input" type="number" min="0" [step]="form.permiteDecimales ? 0.05 : 1" [(ngModel)]="form.stockMinimo" /></div>
          @if (!articleId()) {
            <div class="field"><label for="ar-cost">Costo inicial</label>
              <input id="ar-cost" class="input" type="number" min="0" step="0.01" [(ngModel)]="form.costoInicial" /></div>
          }
          <div class="field"><label for="ar-price">Precio al cliente {{ needsPrice() ? '(obligatorio)' : '' }}</label>
            <input id="ar-price" class="input" type="number" min="0" step="0.01" [(ngModel)]="form.precioVenta" /></div>
          <div class="field"><label for="ar-sup">Proveedor habitual</label>
            <input id="ar-sup" class="input" [(ngModel)]="form.proveedor" /></div>
          <div class="field"><label for="ar-icon">Ícono</label>
            <select id="ar-icon" class="input" [(ngModel)]="form.icono">
              <option [ngValue]="null">Según el tipo</option>
              @for (i of icons; track i) { <option [value]="i">{{ i }}</option> }
            </select></div>
          <label class="check full"><input type="checkbox" [(ngModel)]="form.permiteDecimales" /> Permite decimales (jeringas, litros, metros…)</label>
          @if (form.tipo === 'Supply') {
            <label class="check full"><input type="checkbox" [(ngModel)]="form.seCobraPorUnidad" /> Se cobra al cliente por {{ unitLabel(form.unidad) }} (conectores, cable…)</label>
          }
          <label class="check full"><input type="checkbox" [(ngModel)]="form.controlaSerie" /> Controla número de serie (repuestos caros: SSD, routers)</label>
        </div>
        @if (error()) { <p class="form-error" role="alert">{{ error() }}</p> }
      }
      <ng-container footer>
        <button type="button" class="btn btn-secondary" (click)="close()">Cancelar</button>
        <button type="button" class="btn btn-primary" [disabled]="busy() || loading()" (click)="save()">
          {{ busy() ? 'Guardando…' : 'Guardar artículo' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class ArticleEditorDialog {
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);
  readonly articleId = input<string | null>(null);
  readonly closed = output<void>();
  readonly saved = output<void>();

  protected readonly kinds: ItemKind[] = ['SparePart', 'Supply', 'SaleProduct', 'Tool'];
  protected readonly kindLabel = KIND_LABEL;
  protected readonly units = UNIT_OPTIONS;
  protected readonly icons = ICON_CHOICES;
  protected form: SaveArticle = { ...EMPTY };
  protected readonly busy = signal(false);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    queueMicrotask(async () => {
      const id = this.articleId();
      if (!id) return;
      this.loading.set(true);
      try {
        const a = await firstValueFrom(this.api.article(id));
        this.form = {
          codigo: a.codigo, nombre: a.nombre, categoria: a.categoria, tipo: a.tipo, unidad: a.unidad, permiteDecimales: a.permiteDecimales,
          seCobraPorUnidad: a.seCobraPorUnidad, stockMinimo: a.stockMinimo, costoInicial: null, precioVenta: a.precio, controlaSerie: a.controlaSerie,
          icono: a.icono, proveedor: a.proveedor, activo: a.activo,
        };
      } catch (e) {
        this.error.set(errorText(e, 'No pudimos cargar el artículo.'));
      } finally {
        this.loading.set(false);
      }
    });
  }

  protected unitLabel(u: SaveArticle['unidad']): string { return unitName(u); }
  protected needsPrice(): boolean { return this.form.tipo === 'SparePart' || (this.form.tipo === 'Supply' && this.form.seCobraPorUnidad); }
  protected onKind(kind: ItemKind): void { if (kind !== 'Supply') this.form.seCobraPorUnidad = false; }
  protected close(): void { if (!this.busy()) this.closed.emit(); }

  protected async save(): Promise<void> {
    if (!this.form.codigo.trim() || !this.form.nombre.trim()) {
      this.error.set('Escribe el código y el nombre.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.saveArticle(this.articleId(), {
        ...this.form,
        stockMinimo: Number(this.form.stockMinimo) || 0,
        costoInicial: this.form.costoInicial === null ? null : Number(this.form.costoInicial),
        precioVenta: this.form.precioVenta === null || (this.form.precioVenta as unknown) === '' ? null : Number(this.form.precioVenta),
      }));
      this.toaster.show(this.articleId() ? 'Artículo actualizado.' : 'Artículo creado.');
      this.saved.emit();
      this.closed.emit();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
