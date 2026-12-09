import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { ArticleRow } from '../../../interfaces/inventory/workshop-contracts';
import { Modal } from '../../../shared/modal';
import { Toaster } from '../../../shared/ui';
import { isKit, unitName, withUnit } from './inventory-format';
import { errorText } from './inventory-state';

/** Traspaso (bodega → kit u otra ubicación) o ajuste por conteo de un artículo. */
@Component({
  selector: 'nx-stock-move-dialog',
  imports: [Modal, FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  template: `
    <nx-modal [title]="mode() === 'transfer' ? 'Traspasar a un kit' : 'Ajustar por conteo'" [subtitle]="item().nombre" (closed)="close()">
      <div class="form-grid">
        @if (mode() === 'transfer') {
          <div class="field"><label for="mv-from">Desde</label>
            <select id="mv-from" class="input" [(ngModel)]="from">
              @for (u of item().ubicaciones; track u.ubicacionId) {
                <option [value]="u.ubicacionId">{{ u.nombre }} · {{ label(u.cantidad - u.reservado) }} disp.</option>
              }
            </select></div>
          <div class="field"><label for="mv-to">Hacia</label>
            <select id="mv-to" class="input" [(ngModel)]="to">
              @for (l of destinations(); track l.id) { <option [value]="l.id">{{ l.nombre }}</option> }
            </select></div>
          <div class="field"><label for="mv-q">Cantidad ({{ plural() }})</label>
            <input id="mv-q" class="input" type="number" min="0" [step]="item().permiteDecimales ? 0.05 : 1" inputmode="decimal" [(ngModel)]="quantity" /></div>
          <div class="field"><label for="mv-note">Nota</label>
            <input id="mv-note" class="input" [(ngModel)]="note" placeholder="Opcional" /></div>
        } @else {
          <div class="field"><label for="mv-loc">Ubicación contada</label>
            <select id="mv-loc" class="input" [(ngModel)]="from">
              @for (l of allLocations(); track l.id) { <option [value]="l.id">{{ l.nombre }} · hay {{ label(current(l.id)) }}</option> }
            </select></div>
          <div class="field"><label for="mv-count">Cantidad contada ({{ plural() }})</label>
            <input id="mv-count" class="input" type="number" min="0" [step]="item().permiteDecimales ? 0.05 : 1" inputmode="decimal" [(ngModel)]="quantity" /></div>
          <div class="field full"><label for="mv-why">Motivo (obligatorio)</label>
            <input id="mv-why" class="input" [(ngModel)]="note" placeholder="Conteo mensual, merma, rotura…" /></div>
          @if (quantity !== null && from) {
            <p class="full text-sm">Diferencia: <b>{{ diff() }}</b></p>
          }
        }
      </div>
      @if (error()) { <p class="form-error" role="alert">{{ error() }}</p> }
      <ng-container footer>
        <button type="button" class="btn btn-secondary" (click)="close()">Cancelar</button>
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="save()">
          {{ busy() ? 'Guardando…' : mode() === 'transfer' ? 'Traspasar' : 'Registrar ajuste' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class StockMoveDialog {
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);
  readonly item = input.required<ArticleRow>();
  readonly mode = input.required<'transfer' | 'adjust'>();
  readonly closed = output<void>();
  readonly saved = output<void>();

  protected from = '';
  protected to = '';
  protected quantity: number | null = null;
  protected note = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly locs = rxResource({ stream: () => this.api.locations() });
  protected readonly allLocations = computed(() => this.locs.hasValue() ? this.locs.value() : []);
  protected readonly destinations = computed(() => {
    const list = this.allLocations().filter((l) => l.id !== this.from);
    return [...list.filter((l) => isKit(l.tipo)), ...list.filter((l) => !isKit(l.tipo))];
  });

  constructor() {
    queueMicrotask(() => {
      const first = this.item().ubicaciones.find((u) => !isKit(u.tipo)) ?? this.item().ubicaciones[0];
      this.from = first?.ubicacionId ?? '';
    });
  }

  protected plural(): string { return unitName(this.item().unidad, true); }
  protected label(v: number): string { return withUnit(v, this.item().unidad); }
  protected current(locationId: string): number {
    return this.item().ubicaciones.find((u) => u.ubicacionId === locationId)?.cantidad ?? 0;
  }
  protected diff(): string {
    const d = (Number(this.quantity) || 0) - this.current(this.from);
    return (d > 0 ? '+' : '') + this.label(d);
  }
  protected close(): void { if (!this.busy()) this.closed.emit(); }

  protected async save(): Promise<void> {
    const q = Number(this.quantity);
    if (!this.from || this.quantity === null || Number.isNaN(q) || q < 0 || (this.mode() === 'transfer' && (!this.to || q <= 0))) {
      this.error.set('Completa las ubicaciones y la cantidad.');
      return;
    }
    if (this.mode() === 'adjust' && !this.note.trim()) {
      this.error.set('Escribe el motivo del ajuste.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const request = this.mode() === 'transfer'
        ? this.api.transfer({ origenId: this.from, destinoId: this.to, lineas: [{ articuloId: this.item().id, cantidad: q, series: null }], solicitudId: null, nota: this.note || null })
        : this.api.adjust({ ubicacionId: this.from, lineas: [{ articuloId: this.item().id, cantidadContada: q }], motivo: this.note.trim() });
      await firstValueFrom(request, { defaultValue: undefined });
      this.toaster.show(this.mode() === 'transfer' ? 'Traspaso registrado.' : 'Ajuste registrado.');
      this.saved.emit();
      this.closed.emit();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
