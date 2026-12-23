import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { LoadMore, injectMobileList } from '../../shared/responsive';

/**
 * Paginación simple para las tablas de la plataforma: «1–10 de 24» y botones anterior/siguiente.
 * En 768 px o menos muestra «Cargar más»: la lista debe acumular las páginas (pageOf con mobile o accumulatePages).
 */
@Component({
  selector: 'nx-pager',
  imports: [LucideDynamicIcon, LoadMore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host {
      display: flex;
      align-items: center;
      gap: 10px;
      padding: 10px 14px;
      border-top: 1px solid var(--color-line);
      font-size: 12.5px;
      color: var(--color-ink-2);
    }
    .pages {
      margin-left: auto;
      display: flex;
      align-items: center;
      gap: 4px;
    }
    .pg {
      display: grid;
      place-items: center;
      min-width: 32px;
      height: 32px;
      padding: 0 6px;
      border: 1px solid var(--color-line);
      border-radius: 8px;
      background: var(--color-surface);
      color: var(--color-ink);
      font: inherit;
      font-weight: 500;
      cursor: pointer;
    }
    .pg:hover:not([disabled]) {
      border-color: var(--color-brand);
    }
    .pg[disabled] {
      opacity: 0.45;
      cursor: default;
    }
    .pg.on {
      background: var(--color-brand);
      border-color: var(--color-brand);
      color: #fff;
    }
    :host(.pager-more) {
      display: block;
      border-top: 0;
    }
    .pg svg {
      width: 16px;
      height: 16px;
    }
  `,
  host: { '[class.pager-more]': 'mobile()' },
  template: `
    @if (mobile()) {
      <nx-load-more [shown]="to()" [total]="total()" (more)="page.set(page() + 1)" />
    } @else {
    <span aria-live="polite">{{ from() }}–{{ to() }} de {{ total() }}</span>
    <nav class="pages" aria-label="Paginación">
      <button type="button" class="pg" [disabled]="page() === 0" (click)="page.set(page() - 1)" aria-label="Página anterior">
        <svg [lucideIcon]="icons.chevronLeft" aria-hidden="true"></svg>
      </button>
      @for (p of pages(); track $index) {
        @if (p < 0) {
          <span class="px-1">…</span>
        } @else {
          <button type="button" class="pg" [class.on]="p === page()" [attr.aria-current]="p === page() ? 'page' : null" (click)="page.set(p)">{{ p + 1 }}</button>
        }
      }
      <button type="button" class="pg" [disabled]="page() >= count() - 1" (click)="page.set(page() + 1)" aria-label="Página siguiente">
        <svg [lucideIcon]="icons.chevronRight" aria-hidden="true"></svg>
      </button>
    </nav>
    }
  `,
})
export class Pager {
  protected readonly icons = ICONS;
  protected readonly mobile = injectMobileList();
  readonly total = input.required<number>();
  readonly size = input(10);
  readonly page = model(0);

  protected readonly count = computed(() => Math.max(1, Math.ceil(this.total() / this.size())));
  protected readonly from = computed(() => (this.total() ? this.page() * this.size() + 1 : 0));
  protected readonly to = computed(() => Math.min(this.total(), (this.page() + 1) * this.size()));
  /** Números de página visibles; -1 marca un salto («…»). */
  protected readonly pages = computed(() => {
    const n = this.count();
    const cur = this.page();
    if (n <= 7) return Array.from({ length: n }, (_, i) => i);
    const set = [...new Set([0, n - 1, cur - 1, cur, cur + 1].filter((p) => p >= 0 && p < n))].sort((a, b) => a - b);
    return set.flatMap((p, i) => (i > 0 && p - set[i - 1] > 1 ? [-1, p] : [p]));
  });
}

/** Devuelve la porción de la lista que corresponde a la página; en móvil («Cargar más») devuelve todas hasta esa página. */
export function pageOf<T>(items: readonly T[], page: number, size = 10, mobile = false): T[] {
  return items.slice(mobile ? 0 : page * size, page * size + size);
}
