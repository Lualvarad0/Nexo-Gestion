import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon, LucidePencil, LucidePlus, LucideTrash } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { Recipe } from '../../../interfaces/inventory/workshop-contracts';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { Modal } from '../../../shared/modal';
import { LoadError, Loading, Toaster } from '../../../shared/ui';
import { unitName, withUnit } from './inventory-format';
import { errorText } from './inventory-state';

interface Editor { id: string | null; type: string; lines: { articuloId: string; cantidad: number | null }[] }

/** Configuración de servicio técnico › Inventario: recetas de consumo sugerido y «Permitir stock negativo». */
@Component({
  selector: 'nx-inventory-settings',
  imports: [FormsModule, LucideDynamicIcon, Modal, Loading, LoadError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  template: `
    <section class="card" aria-labelledby="inv-set-title">
      <div class="card-head">
        <div><h2 id="inv-set-title">Inventario del taller</h2><p>Reglas de stock y consumo sugerido por tipo de servicio.</p></div>
      </div>
      <div style="padding: 16px">
        <label class="check">
          <input type="checkbox" [ngModel]="allowNegative()" (ngModelChange)="saveNegative($event)" [disabled]="busy()" />
          Permitir stock negativo
        </label>
        <p class="muted-sm" style="margin-top: 4px">Desactivado por defecto: ningún movimiento puede dejar una existencia por debajo de cero.
          Actívalo solo si a veces usas materiales antes de registrar su entrada.</p>
      </div>
    </section>

    <section class="card" aria-labelledby="recipes-title">
      <div class="card-head">
        <div><h2 id="recipes-title">Recetas de consumo sugerido</h2>
          <p>Al elegir el tipo de servicio en una orden, sus materiales se cargan solos y el técnico solo ajusta cantidades.</p></div>
        <button type="button" class="btn btn-sm btn-soft" (click)="open(null)"><svg [lucideIcon]="i.plus" aria-hidden="true"></svg> Nueva receta</button>
      </div>
      @if (recipes.isLoading() && !recipes.hasValue()) {
        <div class="empty-row"><nx-loading /></div>
      } @else if (recipes.error()) {
        <div class="empty-row"><nx-load-error message="No pudimos cargar las recetas." /></div>
      } @else {
        @for (r of recipes.value(); track r.id) {
          <div class="kit-line" style="grid-template-columns: minmax(0, 1fr) auto">
            <div><b>{{ r.tipoServicio }}</b>
              <span class="muted-sm">{{ summary(r) }}</span></div>
            <div class="row-acts">
              <button type="button" class="icon-btn" [attr.aria-label]="'Editar ' + r.tipoServicio" (click)="open(r)"><svg [lucideIcon]="i.edit" aria-hidden="true"></svg></button>
              <button type="button" class="icon-btn" [attr.aria-label]="'Eliminar ' + r.tipoServicio" (click)="remove(r)"><svg [lucideIcon]="i.trash" aria-hidden="true"></svg></button>
            </div>
          </div>
        } @empty {
          <p class="empty-row muted-sm">Aún no hay recetas.</p>
        }
      }
    </section>

    @if (editor(); as e) {
      <nx-modal [title]="e.id ? 'Editar receta' : 'Nueva receta'" [wide]="true" (closed)="close()">
        <div class="field"><label for="rc-type">Tipo de servicio</label>
          <input id="rc-type" class="input" [(ngModel)]="e.type" placeholder="Mantenimiento preventivo de laptop" /></div>
        <h3 class="mt-4 mb-2 text-sm font-semibold">Materiales</h3>
        <div class="lines">
          @for (l of e.lines; track $index; let n = $index) {
            <div class="line" style="grid-template-columns: minmax(0, 1fr) 140px 36px">
              <div class="field"><label [for]="'rc-a' + n">Artículo</label>
                <select [id]="'rc-a' + n" class="input" [(ngModel)]="l.articuloId">
                  <option value="">Elige…</option>
                  @for (a of articles(); track a.id) { <option [value]="a.id">{{ a.nombre }}</option> }
                </select></div>
              <div class="field"><label [for]="'rc-q' + n">Cantidad {{ unitOf(l.articuloId) }}</label>
                <input [id]="'rc-q' + n" class="input" type="number" min="0" step="0.01" inputmode="decimal" [(ngModel)]="l.cantidad" /></div>
              <button type="button" class="icon-btn" aria-label="Quitar material" (click)="e.lines.splice(n, 1)"><svg [lucideIcon]="i.trash" aria-hidden="true"></svg></button>
            </div>
          }
        </div>
        <button type="button" class="btn btn-ghost btn-sm mt-2" (click)="e.lines.push({ articuloId: '', cantidad: null })">
          <svg [lucideIcon]="i.plus" aria-hidden="true"></svg> Agregar material</button>
        @if (error()) { <p class="form-error" role="alert">{{ error() }}</p> }
        <ng-container footer>
          <button type="button" class="btn btn-secondary" (click)="close()">Cancelar</button>
          <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="save(e)">Guardar receta</button>
        </ng-container>
      </nx-modal>
    }
  `,
  styles: ':host { display: flex; flex-direction: column; gap: 16px; }',
})
export class InventorySettings {
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);
  private readonly confirm = inject(ConfirmDialogService);
  protected readonly i = { plus: LucidePlus.icon, edit: LucidePencil.icon, trash: LucideTrash.icon };

  protected readonly recipes = rxResource({ stream: () => this.api.recipes() });
  private readonly settings = rxResource({ stream: () => this.api.settings() });
  private readonly items = rxResource({ stream: () => this.api.articles({ tipo: 'taller' }) });
  protected readonly articles = computed(() => (this.items.hasValue() ? this.items.value().items : []));
  protected readonly allowNegative = signal(false);
  protected readonly editor = signal<Editor | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    effect(() => {
      const value = this.settings.hasValue() ? this.settings.value().permitirStockNegativo : false;
      untracked(() => this.allowNegative.set(value));
    });
  }

  protected summary(r: Recipe): string {
    return r.lineas.map((l) => `${withUnit(l.cantidad, l.unidad)} de ${l.nombre}`).join(' · ') || 'Sin materiales';
  }

  protected unitOf(id: string): string {
    const a = this.articles().find((x) => x.id === id);
    return a ? `(${unitName(a.unidad, true)})` : '';
  }

  protected open(r: Recipe | null): void {
    this.error.set(null);
    this.editor.set({ id: r?.id ?? null, type: r?.tipoServicio ?? '', lines: r ? r.lineas.map((l) => ({ articuloId: l.articuloId, cantidad: l.cantidad })) : [{ articuloId: '', cantidad: null }] });
  }

  protected close(): void { if (!this.busy()) this.editor.set(null); }

  protected async save(e: Editor): Promise<void> {
    const lines = e.lines.filter((l) => l.articuloId);
    if (!e.type.trim() || lines.some((l) => !l.cantidad || l.cantidad <= 0)) {
      this.error.set('Escribe el tipo de servicio y una cantidad mayor que cero en cada material.');
      return;
    }
    await this.run(() => firstValueFrom(this.api.saveRecipe(e.id, { tipoServicio: e.type.trim(), lineas: lines.map((l) => ({ articuloId: l.articuloId, cantidad: Number(l.cantidad) })) }), { defaultValue: undefined }),
      'Receta guardada.', () => { this.editor.set(null); this.recipes.reload(); });
  }

  protected async remove(r: Recipe): Promise<void> {
    const answer = await this.confirm.confirm({ title: 'Eliminar receta', message: `Las órdenes dejarán de sugerir materiales para «${r.tipoServicio}».`, tone: 'danger', confirmText: 'Eliminar' });
    if (answer !== 'confirm') return;
    await this.run(() => firstValueFrom(this.api.deleteRecipe(r.id), { defaultValue: undefined }), 'Receta eliminada.', () => this.recipes.reload());
  }

  protected async saveNegative(value: boolean): Promise<void> {
    this.allowNegative.set(value);
    await this.run(() => firstValueFrom(this.api.saveSettings({ permitirStockNegativo: value })),
      value ? 'Ahora se permite stock negativo.' : 'El stock ya no puede quedar negativo.', () => this.settings.reload());
  }

  private async run(action: () => Promise<unknown>, message: string, after: () => void): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
      this.toaster.show(message);
      after();
    } catch (err) {
      this.error.set(errorText(err));
      this.toaster.show(errorText(err), 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
