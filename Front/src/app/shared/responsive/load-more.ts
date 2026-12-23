import { ChangeDetectionStrategy, Component, Signal, input, linkedSignal, output } from '@angular/core';

/** «Cargar más»: reemplaza la paginación numérica en móvil. Muestra cuántos registros se ven y pide la página siguiente. */
@Component({
  selector: 'nx-load-more',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'load-more' },
  template: `
    <span class="small muted" aria-live="polite">{{ shown() }} de {{ total() }}</span>
    @if (shown() < total()) {
      <button type="button" class="btn btn-secondary" [disabled]="busy()" (click)="more.emit()">{{ busy() ? 'Cargando…' : 'Cargar más' }}</button>
    }
  `,
})
export class LoadMore {
  readonly shown = input.required<number>();
  readonly total = input.required<number>();
  readonly busy = input(false);
  readonly more = output<void>();
}

/** Página recibida del servidor: sus elementos y si es la primera (al cambiar filtros u orden la lista vuelve a empezar). */
export interface PageChunk<T> {
  items: readonly T[];
  first: boolean;
}

/**
 * Acumula las páginas de una lista paginada en el servidor para «Cargar más» en móvil: la primera página reemplaza la lista y
 * las siguientes se agregan al final. En escritorio se siguen usando los elementos de la página actual.
 */
export function accumulatePages<T>(source: () => PageChunk<T> | undefined): Signal<readonly T[]> {
  return linkedSignal<PageChunk<T> | undefined, readonly T[]>({
    source,
    computation: (current, previous) => {
      if (!current) return previous?.value ?? [];
      return current.first || !previous ? current.items : [...previous.value, ...current.items];
    },
  });
}
