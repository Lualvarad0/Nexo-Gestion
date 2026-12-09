import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideBackpack, LucideDynamicIcon, LucideHammer, LucideSend } from '@lucide/angular';
import { firstValueFrom, of } from 'rxjs';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { KitLine } from '../../../interfaces/inventory/workshop-contracts';
import { EmptyState, LoadError, Loading, Toaster } from '../../../shared/ui';
import { isKit, itemIcon, qty, shortDay, toolLook, withUnit } from './inventory-format';
import { errorText, InventoryState } from './inventory-state';

/** Pestaña «Mi kit»: lo que lleva el técnico contra el ideal, solicitud de reposición y herramientas a su cargo. */
@Component({
  selector: 'nx-kit-tab',
  imports: [FormsModule, LucideDynamicIcon, EmptyState, Loading, LoadError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  template: `
    @if (state.canManage()) {
      <div class="toolbar card" style="border-bottom: 1px solid var(--color-line)">
        <label for="kit-pick" class="text-sm font-semibold">Kit de</label>
        <select id="kit-pick" class="input" style="width: auto; min-width: 240px" [ngModel]="kitId()" (ngModelChange)="kitId.set($event); editing.set(false)">
          @for (k of kits(); track k.id) { <option [value]="k.id">{{ k.nombre }}{{ k.responsable ? ' · ' + k.responsable : '' }}</option> }
        </select>
        @if (pending.hasValue() && pending.value().length) {
          <span class="tag" data-tone="amber">{{ pending.value().length }} {{ pending.value().length === 1 ? 'solicitud pendiente' : 'solicitudes pendientes' }}</span>
        }
      </div>
    }

    @if (kit.isLoading() && !kit.hasValue()) {
      <nx-loading />
    } @else if (kit.error()) {
      <div class="card empty-row"><nx-load-error [message]="loadMessage()" /></div>
    } @else if (kit.hasValue() && kit.value(); as k) {
      <div class="kit-grid">
        <section class="card" aria-labelledby="kit-title">
          <div class="card-head">
            <div>
              <h2 id="kit-title">{{ k.nombre }}{{ k.vehiculo ? ' · ' + k.vehiculo : '' }}</h2>
              <p>{{ k.porReponer ? k.porReponer + (k.porReponer === 1 ? ' artículo por reponer' : ' artículos por reponer') : 'Todo completo' }}</p>
            </div>
            <div class="inv-actions">
              @if (state.canManage()) {
                <button type="button" class="btn btn-sm btn-secondary" (click)="toggleEdit()">{{ editing() ? 'Cancelar' : 'Editar ideales' }}</button>
                @if (editing()) { <button type="button" class="btn btn-sm btn-primary" [disabled]="busy()" (click)="saveIdeals()">Guardar ideales</button> }
              }
              @if (!editing()) {
                <button type="button" class="btn btn-sm btn-soft" [disabled]="busy() || k.solicitudPendiente || !k.porReponer" (click)="request()">
                  <svg [lucideIcon]="i.send" aria-hidden="true"></svg> {{ k.solicitudPendiente ? 'Reposición solicitada' : 'Solicitar reposición' }}</button>
              }
            </div>
          </div>
          @for (l of k.lineas; track l.articuloId) {
            @let p = pill(l);
            <div class="kit-line">
              <div class="ident" style="min-width: 0">
                <span class="tile sm" data-tone="teal"><svg [lucideIcon]="icon(l)" aria-hidden="true"></svg></span>
                <span><b>{{ l.nombre }}</b><span class="meta">{{ withUnit(l.actual, l.unidad) }} de {{ qty(l.ideal) }} ideales</span></span>
              </div>
              <div class="meter-wrap">
                <div class="meter" [attr.data-tone]="p.tone" role="img" [attr.aria-label]="qty(l.actual) + ' de ideal ' + qty(l.ideal)">
                  <span [style.width.%]="l.ideal ? Math.min(100, (l.actual / l.ideal) * 100) : 100"></span></div>
              </div>
              @if (editing()) {
                <input class="input ideal-input" type="number" min="0" [step]="l.permiteDecimales ? 0.05 : 1" inputmode="decimal"
                  [attr.aria-label]="'Cantidad ideal de ' + l.nombre" [ngModel]="ideals()[l.articuloId]" (ngModelChange)="setIdeal(l.articuloId, $event)" />
              } @else {
                <span class="tag" [attr.data-tone]="p.tone">{{ p.text }}</span>
              }
            </div>
          } @empty {
            <div class="empty-row"><nx-empty [icon]="i.kit" title="Este kit aún no tiene artículos ideales" /></div>
          }
          <p class="note">Lo que uses en las visitas se descuenta de este kit, no de la bodega.</p>
        </section>

        <section class="card" aria-labelledby="kit-tools">
          <div class="card-head"><div><h2 id="kit-tools">Herramientas a mi cargo</h2><p>{{ k.herramientas.length }} en uso</p></div></div>
          @for (t of k.herramientas; track t.id) {
            @let st = look(t.estado, t.vencida);
            <div class="kit-line" style="grid-template-columns: minmax(0, 1fr) auto">
              <div class="ident" style="min-width: 0">
                <span class="tile sm" data-tone="amber"><svg [lucideIcon]="i.hammer" aria-hidden="true"></svg></span>
                <span><b>{{ t.nombre }}</b><span class="meta">{{ t.codigo }}{{ t.devolverEl ? ' · devolver el ' + day(t.devolverEl) : '' }}</span></span>
              </div>
              <span class="tag" [attr.data-tone]="st.tone">{{ st.text }}</span>
            </div>
          } @empty {
            <div class="empty-row"><nx-empty [icon]="i.hammer" title="No tienes herramientas prestadas" /></div>
          }
        </section>
      </div>
    }
  `,
})
export class KitTab {
  protected readonly state = inject(InventoryState);
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);
  protected readonly i = { send: LucideSend.icon, kit: LucideBackpack.icon, hammer: LucideHammer.icon };
  protected readonly qty = qty;
  protected readonly withUnit = withUnit;
  protected readonly look = toolLook;
  protected readonly day = shortDay;
  protected readonly Math = Math;

  protected readonly kits = computed(() =>
    (this.state.locations.hasValue() ? this.state.locations.value() : []).filter((l) => isKit(l.tipo)));
  /** Mi kit por defecto; el administrador puede elegir el de cualquier técnico. */
  protected readonly kitId = linkedSignal(() => this.state.permissions()?.miKitId ?? this.kits()[0]?.id ?? '');
  protected readonly editing = signal(false);
  protected readonly busy = signal(false);
  protected readonly ideals = signal<Record<string, number>>({});

  protected readonly kit = rxResource({
    params: () => ({ id: this.kitId(), mine: this.state.permissions()?.miKitId, v: this.state.version() }),
    stream: ({ params }) => (params.id ? (params.id === params.mine ? this.api.myKit() : this.api.kit(params.id)) : of(null)),
  });
  protected readonly pending = rxResource({
    params: () => (this.state.canManage() ? this.state.version() : undefined),
    stream: () => this.api.pendingRequests(),
  });

  protected loadMessage(): string {
    return this.kitId() ? 'No pudimos cargar el kit.' : 'No tienes un kit asignado. Pide a bodega que te asigne uno.';
  }

  protected icon(l: KitLine) { return itemIcon(l.icono, 'Supply'); }

  protected pill(l: KitLine): { text: string; tone: string } {
    if (l.faltante <= 0) return { text: 'Completo', tone: 'green' };
    return { text: `Reponer ${qty(l.faltante)}`, tone: l.actual <= 0 ? 'red' : 'amber' };
  }

  protected toggleEdit(): void {
    if (!this.editing() && this.kit.hasValue() && this.kit.value())
      this.ideals.set(Object.fromEntries(this.kit.value()!.lineas.map((l) => [l.articuloId, l.ideal])));
    this.editing.update((v) => !v);
  }

  protected setIdeal(id: string, value: number): void { this.ideals.update((all) => ({ ...all, [id]: Number(value) || 0 })); }

  protected async saveIdeals(): Promise<void> {
    await this.run(() => firstValueFrom(this.api.saveKitTargets(this.kitId(), Object.entries(this.ideals())
      .filter(([, ideal]) => ideal > 0).map(([articuloId, ideal]) => ({ articuloId, ideal })))), 'Cantidades ideales guardadas.');
    this.editing.set(false);
  }

  protected async request(): Promise<void> {
    await this.run(() => firstValueFrom(this.api.requestReplenishment(this.kitId(), null)), 'Solicitud de reposición enviada a bodega.');
  }

  private async run(action: () => Promise<unknown>, message: string): Promise<void> {
    this.busy.set(true);
    try {
      await action();
      this.toaster.show(message);
      this.state.changed();
    } catch (e) {
      this.toaster.show(errorText(e), 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
