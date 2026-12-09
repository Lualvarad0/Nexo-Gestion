import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { ICONS } from '../../shared/icons';
import { EXIT_REASONS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { Toaster } from '../../shared/ui';
import { StockApi } from '../../api/stock';
import { parseSerials } from '../../shared/serials';

/** Salida o traslado de un producto entre ubicaciones. Emite «done» cuando el movimiento quedó registrado. */
@Component({
  selector: 'nx-move-dialog',
  imports: [Modal, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal [title]="kind() === 'transfer' ? 'Trasladar entre ubicaciones' : 'Registrar salida'"
      [subtitle]="kind() === 'transfer' ? 'Descuenta en el origen y suma en el destino en el mismo momento' : 'El movimiento queda en el historial del producto'"
      (closed)="closed.emit()">
      @if (error(); as e) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
      }
      @if (options.value(); as opt) {
        <div class="form-grid">
          <div class="field full">
            <label for="mv1">Producto</label>
            <select id="mv1" class="input" [(ngModel)]="form.productId">
              <option value="">Selecciona un producto</option>
              @for (p of opt.products; track p.id) {
                <option [value]="p.id">{{ p.name }} · {{ p.code }}</option>
              }
            </select>
          </div>
          <div class="field">
            <label for="mv2">{{ kind() === 'transfer' ? 'Desde' : 'Ubicación' }}</label>
            <select id="mv2" class="input" [(ngModel)]="form.from">
              @for (l of opt.locations; track l.id) {
                <option [value]="l.id">{{ l.name }} · {{ l.branchName }}</option>
              }
            </select>
          </div>
          @if (kind() === 'transfer') {
            <div class="field">
              <label for="mv3">Hacia</label>
              <select id="mv3" class="input" [(ngModel)]="form.to">
                @for (l of opt.locations; track l.id) {
                  <option [value]="l.id">{{ l.name }} · {{ l.branchName }}</option>
                }
              </select>
            </div>
          } @else {
            <div class="field">
              <label for="mv3">Motivo</label>
              <select id="mv3" class="input" [(ngModel)]="form.reason">
                @for (r of reasons; track r) {
                  <option [value]="r">{{ r }}</option>
                }
              </select>
            </div>
          }
          <div class="field">
            <label for="mv4">Cantidad</label>
            <input id="mv4" class="input num" type="number" min="1" [(ngModel)]="form.quantity" />
          </div>
          <div class="field">
            <label for="mv5">Series (si aplica)</label>
            <input id="mv5" class="input mono" placeholder="Separadas por coma" [(ngModel)]="form.serials" />
          </div>
          <div class="field full">
            <label for="mv6">{{ kind() === 'transfer' ? 'Motivo' : 'Observación' }}</label>
            <input id="mv6" class="input" [placeholder]="kind() === 'transfer' ? 'Ej.: reposición de tienda' : 'Opcional'" [(ngModel)]="form.note" />
          </div>
        </div>
      }
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button class="btn btn-primary" [disabled]="busy() || !form.productId" (click)="save()">{{ kind() === 'transfer' ? 'Trasladar' : 'Registrar salida' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class MoveDialog implements OnInit {
  private readonly api = inject(StockApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly reasons = EXIT_REASONS;

  readonly kind = input.required<'exit' | 'transfer'>();
  readonly productId = input<string>();
  readonly locationId = input<string>();
  readonly closed = output<void>();
  readonly done = output<void>();

  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected form = { productId: '', from: '', to: '', reason: EXIT_REASONS[0], quantity: 1, serials: '', note: '' };
  private readonly defaults = computed(() => this.options.value());

  ngOnInit(): void {
    this.form.productId = this.productId() ?? '';
    this.form.from = this.locationId() ?? '';
  }

  protected async save(): Promise<void> {
    const opt = this.defaults();
    const f = this.form;
    const from = f.from || opt?.locations[0]?.id || '';
    const to = f.to || opt?.locations.find((l) => l.id !== from)?.id || '';
    this.busy.set(true);
    this.error.set(null);
    try {
      if (this.kind() === 'transfer') {
        await firstValueFrom(this.api.transfer({ productId: f.productId, fromLocationId: from, toLocationId: to, quantity: Number(f.quantity), serials: parseSerials(f.serials), reason: f.note || null }), { defaultValue: undefined });
        this.toaster.show(`${f.quantity} u. trasladadas a ${opt?.locations.find((l) => l.id === to)?.name}.`);
      } else {
        await firstValueFrom(this.api.exit({ productId: f.productId, locationId: from, quantity: Number(f.quantity), reason: f.reason, serials: parseSerials(f.serials), note: f.note || null }), { defaultValue: undefined });
        this.toaster.show('Salida registrada.');
      }
      this.done.emit();
    } catch (e) {
      this.error.set((e as ApiError).message);
    } finally {
      this.busy.set(false);
    }
  }
}
