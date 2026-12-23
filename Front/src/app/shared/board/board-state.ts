import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Subject, catchError, concatMap, firstValueFrom, of } from 'rxjs';
import { Toaster } from '../toaster';

export interface BoardLayout { order: string[]; hidden: string[]; widths: Record<string, number> }

/** Bloque de un tablero: ancho original y anchos que admite, en columnas de 12 (4 = S, 6 = M, 8 = L, 12 = XL). */
export interface BoardBlock { title: string; width: number; widths: number[]; bare?: boolean }

const EMPTY_LAYOUT: BoardLayout = { order: [], hidden: [], widths: {} };

@Injectable({ providedIn: 'root' })
export class BoardApi {
  private readonly http = inject(HttpClient);
  load(panel: string) { return this.http.get<BoardLayout>(`/api/perfil/tableros/${panel}`); }
  save(panel: string, layout: BoardLayout) { return this.http.put<void>(`/api/perfil/tableros/${panel}`, layout); }
  reset(panel: string) { return this.http.delete<void>(`/api/perfil/tableros/${panel}`); }
}

/**
 * Orden, bloques ocultos y anchos de un tablero, guardados por usuario. Si no hay nada guardado o no se puede leer, queda
 * la disposición por defecto: el orden en que se declaran los bloques. Se crea en un contexto de inyección.
 */
export class BoardState {
  private readonly api = inject(BoardApi);
  private readonly toaster = inject(Toaster);
  private readonly saves = new Subject<BoardLayout>();
  private readonly saved = rxResource({ stream: () => this.api.load(this.panel).pipe(catchError(() => of(EMPTY_LAYOUT))) });
  private readonly layout = linkedSignal<BoardLayout>(() => (this.saved.hasValue() ? { ...EMPTY_LAYOUT, ...this.saved.value() } : EMPTY_LAYOUT));

  readonly editing = signal(false);
  readonly restoring = signal(false);
  readonly ready = computed(() => !this.saved.isLoading());
  /** Lo guardado primero y, detrás, los bloques que no existían cuando se guardó. */
  private readonly all = computed(() => {
    const saved = this.layout().order.filter((id) => id in this.blocks);
    return [...saved, ...Object.keys(this.blocks).filter((id) => !saved.includes(id))];
  });
  readonly order = computed(() => this.all().filter((id) => !this.layout().hidden.includes(id)));
  readonly hidden = computed(() => this.all().filter((id) => this.layout().hidden.includes(id)));

  constructor(readonly panel: string, readonly blocks: Record<string, BoardBlock>) {
    // En fila: si se mueven dos bloques seguidos, el último en guardarse es siempre el último movimiento.
    this.saves.pipe(concatMap((layout) => this.api.save(panel, layout).pipe(catchError(() => {
      this.toaster.show('No pudimos guardar tu diseño. Inténtalo de nuevo.', 'err');
      return EMPTY;
    }))), takeUntilDestroyed()).subscribe();
  }

  width(id: string): number {
    const width = this.layout().widths[id];
    return this.blocks[id].widths.includes(width) ? width : this.blocks[id].width;
  }

  resize(id: string, width: number): void { this.change({ widths: { ...this.layout().widths, [id]: width } }); }
  hide(id: string): void { this.change({ hidden: [...this.layout().hidden, id] }); }
  add(id: string): void { this.change({ hidden: this.layout().hidden.filter((h) => h !== id) }); }

  /** Mueve un bloque visible y conserva los ocultos al final. */
  move(from: number, to: number): void {
    const order = [...this.order()];
    if (from === to || to < 0 || to >= order.length) return;
    order.splice(to, 0, ...order.splice(from, 1));
    this.change({ order: [...order, ...this.hidden()] });
  }

  private change(part: Partial<BoardLayout>): void {
    this.layout.update((layout) => ({ ...layout, order: this.all(), ...part }));
    this.saves.next(this.layout());
  }

  async restore(): Promise<void> {
    this.restoring.set(true);
    try {
      await firstValueFrom(this.api.reset(this.panel));
      this.layout.set(EMPTY_LAYOUT);
      this.toaster.show('Diseño original restaurado');
    } catch {
      this.toaster.show('No pudimos restaurar el diseño.', 'err');
    } finally {
      this.restoring.set(false);
    }
  }

  finish(): void {
    this.editing.set(false);
    this.toaster.show('Diseño guardado');
  }
}
