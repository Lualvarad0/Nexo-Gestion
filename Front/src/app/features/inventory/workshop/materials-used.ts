import { ResponsiveTable } from '../../../shared/responsive';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideCircleCheck, LucideDynamicIcon, LucideMinus, LucidePlus, LucideSearch, LucideSparkles, LucideX } from '@lucide/angular';
import { debounceTime, distinctUntilChanged, firstValueFrom, of, switchMap } from 'rxjs';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { ArticleSearchResult, MaterialLine, Materials } from '../../../interfaces/inventory/workshop-contracts';
import { LoadError, Loading, Toaster } from '../../../shared/ui';
import { itemIcon, KIND_LABEL, KIND_TONE, money, qty, unitName, withUnit } from './inventory-format';
import { errorText } from './inventory-state';

interface Draft { articuloId: string; nombre: string; codigo: string; tipo: MaterialLine['tipo']; unidad: MaterialLine['unidad'];
  permiteDecimales: boolean; icono: string | null; ubicacionId: string; ubicacion: string; cantidad: number; disponible: number;
  costoUnitario: number | null; precioUnitario: number; seCobra: boolean; sugerido: boolean }

/**
 * «Materiales usados» de una orden de servicio o de una visita. Carga la receta del tipo de servicio, permite ajustar
 * cantidades y confirma: el servidor descuenta el stock (del kit del técnico en sitio, de la bodega en taller), consume las
 * reservas y pasa lo cobrable al cobro de la orden. Tras confirmar, las líneas quedan en solo lectura.
 */
@Component({
  selector: 'nx-materiales-usados',
  imports: [ResponsiveTable, FormsModule, LucideDynamicIcon, Loading, LoadError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./workshop.css', './materials-used.css'],
  templateUrl: './materials-used.html',
})
export class MaterialsUsed {
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);

  readonly kind = input<'orden' | 'visita'>('orden');
  readonly id = input.required<string>();
  /** En «Finalizar visita» el componente va dentro de un modal: sin cabecera propia. */
  readonly embedded = input(false);
  readonly confirmed = output<Materials>();

  protected readonly i = {
    minus: LucideMinus.icon, plus: LucidePlus.icon, search: LucideSearch.icon, x: LucideX.icon, ok: LucideCircleCheck.icon,
    spark: LucideSparkles.icon,
  };
  protected readonly qty = qty;
  protected readonly money = money;
  protected readonly withUnit = withUnit;
  protected readonly unitName = unitName;
  protected readonly kindLabel = KIND_LABEL;
  protected readonly kindTone = KIND_TONE;
  protected readonly itemIcon = itemIcon;

  protected readonly data = rxResource({
    params: () => ({ kind: this.kind(), id: this.id() }),
    stream: ({ params }) => this.api.materials(params.kind, params.id),
  });
  protected readonly view = computed(() => (this.data.hasValue() ? this.data.value() : null));
  protected readonly lines = signal<Draft[]>([]);
  protected readonly serviceType = signal<string | null>(null);
  readonly dirty = signal(false);
  readonly pending = computed(() => this.busy() || this.data.isLoading() || !this.view() ||
    this.dirty() || (this.lines().length > 0 && !this.view()?.confirmado));
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly query = signal('');

  private readonly results = toSignal(
    toObservable(computed(() => ({ q: this.query().trim(), loc: this.view()?.ubicacionPorDefecto.id ?? null }))).pipe(
      debounceTime(250),
      distinctUntilChanged((a, b) => a.q === b.q && a.loc === b.loc),
      switchMap(({ q, loc }) => (q.length >= 2 ? this.api.search(q, loc) : of([] as ArticleSearchResult[]))),
    ),
    { initialValue: [] as ArticleSearchResult[] },
  );
  protected readonly found = computed(() => this.results().filter((r) => !this.lines().some((l) => l.articuloId === r.id)));

  protected readonly readonly = computed(() => !!this.view()?.confirmado || !this.view()?.puedeEditar);
  protected readonly summary = computed(() => {
    const v = this.view();
    const charged = this.lines().reduce((sum, l) => sum + (l.seCobra ? round(l.cantidad * l.precioUnitario) : 0), 0);
    const cost = this.lines().reduce((sum, l) => sum + round(l.cantidad * (l.costoUnitario ?? 0)), 0);
    const labor = v?.resumen.manoDeObra ?? 0;
    return { charged, labor, total: charged + labor, cost, margin: charged + labor - cost };
  });

  constructor() {
    effect(() => {
      const v = this.view();
      if (!v) return;
      untracked(() => {
        this.lines.set(v.lineas.map((l) => ({ ...l })));
        this.serviceType.set(v.tipoServicio);
        this.dirty.set(false);
      });
    });
  }

  protected step(l: Draft): number { return l.permiteDecimales ? 0.05 : 1; }

  protected change(index: number, value: number): void {
    const n = Math.max(0, Number(Number(value).toFixed(3)) || 0);
    this.lines.update((all) => all.map((l, i) => (i === index ? { ...l, cantidad: n } : l)));
    this.dirty.set(true);
  }

  protected bump(index: number, direction: 1 | -1): void {
    const l = this.lines()[index];
    this.change(index, Math.max(0, l.cantidad + direction * this.step(l)));
  }

  protected remove(index: number): void {
    this.lines.update((all) => all.filter((_, i) => i !== index));
    this.dirty.set(true);
  }

  protected add(r: ArticleSearchResult): void {
    const v = this.view();
    if (!v) return;
    this.lines.update((all) => [...all, {
      articuloId: r.id, nombre: r.nombre, codigo: r.codigo, tipo: r.tipo, unidad: r.unidad, permiteDecimales: r.permiteDecimales,
      icono: r.icono, ubicacionId: v.ubicacionPorDefecto.id, ubicacion: v.ubicacionPorDefecto.nombre, cantidad: 1, disponible: r.disponible,
      costoUnitario: null, precioUnitario: r.precio ?? 0, seCobra: r.seCobra, sugerido: false,
    }]);
    this.query.set('');
    this.dirty.set(true);
  }

  protected async setType(type: string | null): Promise<void> {
    this.serviceType.set(type);
    // Sin líneas todavía: guardar el tipo carga la receta sugerida.
    if (!this.lines().length || this.lines().every((l) => l.sugerido)) {
      await this.persist({ tipoServicio: type ?? '', lineas: [] }, null);
    } else {
      this.dirty.set(true);
    }
  }

  protected async waitFor(r: ArticleSearchResult): Promise<void> {
    if (this.kind() !== 'orden') return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.waitForPart(this.id(), r.id, null));
      this.toaster.show(`La orden quedó «Esperando repuesto»: ${r.nombre}.`, 'info');
      this.query.set('');
      this.data.reload();
    } catch (e) {
      this.toaster.show(errorText(e), 'err');
    } finally {
      this.busy.set(false);
    }
  }

  protected async save(): Promise<boolean> {
    return this.persist({
      tipoServicio: this.serviceType(),
      lineas: this.lines().filter((l) => l.cantidad > 0).map((l) => ({ articuloId: l.articuloId, cantidad: l.cantidad, ubicacionId: l.ubicacionId, sugerido: l.sugerido })),
    }, 'Materiales guardados como borrador.');
  }

  protected async confirm(): Promise<void> {
    if (this.dirty() || !!this.view()?.lineas.some((l) => l.id === null)) {
      if (!(await this.save())) return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const result = await firstValueFrom(this.api.confirmMaterials(this.kind(), this.id()));
      this.toaster.show('Materiales confirmados: se descontaron del stock.');
      this.data.set(result);
      this.confirmed.emit(result);
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }

  private async persist(body: { tipoServicio: string | null; lineas: { articuloId: string; cantidad: number; ubicacionId: string | null; sugerido: boolean }[] },
    message: string | null): Promise<boolean> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const result = await firstValueFrom(this.api.saveMaterials(this.kind(), this.id(), body));
      this.data.set(result);
      if (message) this.toaster.show(message);
      return true;
    } catch (e) {
      this.error.set(errorText(e));
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}

function round(value: number): number {
  return Math.round(value * 100) / 100;
}
