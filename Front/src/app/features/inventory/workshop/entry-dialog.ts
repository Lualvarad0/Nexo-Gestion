import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon, LucidePlus, LucideTrash } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import { Modal } from '../../../shared/modal';
import { Toaster } from '../../../shared/ui';
import { errorText } from './inventory-state';
import { isKit, money, todayIso, unitName } from './inventory-format';
import { DateField } from '../../../shared/date';

interface Line { articuloId: string; cantidad: number | null; costoUnitario: number | null; series: string }

/** «Registrar entrada»: factura del proveedor con sus líneas. Recalcula el costo promedio en el servidor. */
@Component({
  selector: 'nx-entry-dialog',
  imports: [DateField, Modal, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  template: `
    <nx-modal title="Registrar entrada" subtitle="Compra a un proveedor: suma stock y actualiza el costo promedio." [wide]="true" (closed)="close()">
      <div class="form-grid">
        <div class="field"><label for="en-sup">Proveedor</label>
          <input id="en-sup" class="input" [(ngModel)]="supplier" placeholder="Intcomex Ecuador" /></div>
        <div class="field"><label for="en-inv">N.º de factura</label>
          <input id="en-inv" class="input" [(ngModel)]="invoice" placeholder="001-002-000012345" /></div>
        <div class="field"><label for="en-date">Fecha</label>
          <nx-date-field inputId="en-date" rule="compra" [(ngModel)]="date" /></div>
        <div class="field"><label for="en-loc">Ingresa a</label>
          <select id="en-loc" class="input" [(ngModel)]="locationId">
            @for (l of warehouses(); track l.id) { <option [value]="l.id">{{ l.nombre }}</option> }
          </select></div>
      </div>

      <h3 class="mt-4 mb-2 text-sm font-semibold">Artículos</h3>
      <div class="lines">
        @for (line of lines(); track $index; let i = $index) {
          <div class="line">
            <div class="field"><label [for]="'en-a' + i">Artículo</label>
              <select [id]="'en-a' + i" class="input" [ngModel]="line.articuloId" (ngModelChange)="set(i, { articuloId: $event })">
                <option value="">Elige…</option>
                @for (a of articles(); track a.id) { <option [value]="a.id">{{ a.nombre }} · {{ a.codigo }}</option> }
              </select></div>
            <div class="field"><label [for]="'en-q' + i">Cantidad {{ unitOf(line.articuloId) }}</label>
              <input [id]="'en-q' + i" class="input" type="number" min="0" [step]="stepOf(line.articuloId)" inputmode="decimal"
                [ngModel]="line.cantidad" (ngModelChange)="set(i, { cantidad: $event })" /></div>
            <div class="field cost"><label [for]="'en-c' + i">Costo unitario</label>
              <input [id]="'en-c' + i" class="input" type="number" min="0" step="0.01" inputmode="decimal"
                [ngModel]="line.costoUnitario" (ngModelChange)="set(i, { costoUnitario: $event })" /></div>
            <button type="button" class="icon-btn" aria-label="Quitar línea" (click)="remove(i)" [disabled]="lines().length === 1">
              <svg [lucideIcon]="icons.trash" aria-hidden="true"></svg></button>
            @if (serialOf(line.articuloId)) {
              <div class="field full" style="grid-column: 1 / -1">
                <label [for]="'en-s' + i">Números de serie (uno por línea)</label>
                <textarea [id]="'en-s' + i" class="input" rows="2" [ngModel]="line.series" (ngModelChange)="set(i, { series: $event })"></textarea>
              </div>
            }
          </div>
        }
      </div>
      <button type="button" class="btn btn-ghost btn-sm mt-2" (click)="add()">
        <svg [lucideIcon]="icons.plus" aria-hidden="true"></svg> Agregar artículo</button>
      <p class="mt-3 text-sm">Total de la factura: <b>{{ total() }}</b></p>
      @if (error()) { <p class="form-error" role="alert">{{ error() }}</p> }

      <ng-container footer>
        <button type="button" class="btn btn-secondary" (click)="close()">Cancelar</button>
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="save()">
          {{ busy() ? 'Guardando…' : 'Registrar entrada' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class EntryDialog {
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);
  readonly articleId = input<string | null>(null);
  readonly closed = output<void>();
  readonly saved = output<void>();
  protected readonly icons = { plus: LucidePlus.icon, trash: LucideTrash.icon };

  protected supplier = '';
  protected invoice = '';
  protected date = todayIso();
  protected locationId = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly lines = signal<Line[]>([]);

  private readonly page = rxResource({ stream: () => this.api.articles({ tipo: 'todos' }) });
  private readonly locs = rxResource({ stream: () => this.api.locations() });
  protected readonly articles = computed(() => (this.page.hasValue() ? this.page.value().items : []));
  protected readonly warehouses = computed(() => {
    const list = (this.locs.hasValue() ? this.locs.value() : []).filter((l) => !isKit(l.tipo));
    if (!this.locationId && list.length) this.locationId = (list.find((l) => l.tipo === 'Warehouse') ?? list[0]).id;
    return list;
  });
  protected readonly total = computed(() =>
    money(this.lines().reduce((sum, l) => sum + (Number(l.cantidad) || 0) * (Number(l.costoUnitario) || 0), 0)));

  constructor() {
    queueMicrotask(() => this.lines.set([{ articuloId: this.articleId() ?? '', cantidad: null, costoUnitario: null, series: '' }]));
  }

  private find(id: string) { return this.articles().find((a) => a.id === id); }
  protected unitOf(id: string): string { const a = this.find(id); return a ? `(${unitName(a.unidad, true)})` : ''; }
  protected stepOf(id: string): number { return this.find(id)?.permiteDecimales ? 0.05 : 1; }
  protected serialOf(id: string): boolean { return this.find(id)?.controlaSerie ?? false; }

  protected set(i: number, patch: Partial<Line>): void {
    this.lines.update((list) => list.map((l, idx) => {
      if (idx !== i) return l;
      const next = { ...l, ...patch };
      if (patch.articuloId && next.costoUnitario === null) next.costoUnitario = this.find(patch.articuloId)?.costo ?? null;
      return next;
    }));
  }
  protected add(): void { this.lines.update((l) => [...l, { articuloId: '', cantidad: null, costoUnitario: null, series: '' }]); }
  protected remove(i: number): void { this.lines.update((l) => l.filter((_, idx) => idx !== i)); }
  protected close(): void { if (!this.busy()) this.closed.emit(); }

  protected async save(): Promise<void> {
    const lines = this.lines().filter((l) => l.articuloId);
    if (!lines.length || lines.some((l) => !l.cantidad || l.cantidad <= 0 || l.costoUnitario === null || l.costoUnitario < 0)) {
      this.error.set('Completa artículo, cantidad y costo de cada línea.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.entry({
        proveedor: this.supplier || null, numeroFactura: this.invoice || null, fecha: this.date || null, ubicacionId: this.locationId || null,
        lineas: lines.map((l) => ({
          articuloId: l.articuloId, cantidad: Number(l.cantidad), costoUnitario: Number(l.costoUnitario),
          series: l.series.trim() ? l.series.split(/\r?\n/).map((s) => s.trim()).filter(Boolean) : null,
        })),
      }), { defaultValue: undefined });
      this.toaster.show('Entrada registrada: se sumó al stock.');
      this.saved.emit();
      this.closed.emit();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
