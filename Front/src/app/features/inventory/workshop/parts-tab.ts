import { ResponsiveTable, accumulatePages, injectMobileList, LoadMore, MobileFilters, ListSearch } from '../../../shared/responsive';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  LucideArrowRightLeft, LucideBan, LucideBoxes, LucideCircleCheck, LucideCircleDollarSign, LucideEllipsis, LucideHistory, LucideLock,
  LucidePencil, LucidePlus, LucideSearch, LucideShoppingCart, LucideSlidersHorizontal, LucideTriangleAlert, LucideDynamicIcon,
} from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { ArticleRow } from '../../../interfaces/inventory/workshop-contracts';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { EmptyState, LoadError, Loading, Toaster } from '../../../shared/ui';
import { downloadCsv, itemIcon, KIND_TONE, kindTag, money, qty, whereIs, withUnit } from './inventory-format';
import { errorText, InventoryState } from './inventory-state';
import { StockMoveDialog } from './stock-move-dialog';

type Kind = '' | 'SparePart' | 'Supply';
type Filter = '' | 'bajoMinimo' | 'reservados';

/** Pestaña «Repuestos e insumos». */
@Component({
  selector: 'nx-parts-tab',
  imports: [ResponsiveTable, LoadMore, MobileFilters, ListSearch, FormsModule, LucideDynamicIcon, RouterLink, EmptyState, Loading, LoadError, StockMoveDialog],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  host: { '(document:keydown.escape)': 'menu.set(null)', '(document:click)': 'menu.set(null)' },
  templateUrl: './parts-tab.html',
})
export class PartsTab {
  protected readonly compactList=injectMobileList();
  protected readonly mobileRows=accumulatePages(()=>{
    const chunk=this.list.value();
    return chunk && {items:chunk.items, first:chunk.pagina===1};
  });

  protected readonly state = inject(InventoryState);
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);
  private readonly confirm = inject(ConfirmDialogService);
  private readonly router = inject(Router);
  protected readonly i = {
    boxes: LucideBoxes.icon, alert: LucideTriangleAlert.icon, lock: LucideLock.icon, money: LucideCircleDollarSign.icon,
    ok: LucideCircleCheck.icon, search: LucideSearch.icon, plus: LucidePlus.icon, more: LucideEllipsis.icon, edit: LucidePencil.icon,
    transfer: LucideArrowRightLeft.icon, adjust: LucideSlidersHorizontal.icon, history: LucideHistory.icon, ban: LucideBan.icon,
    cart: LucideShoppingCart.icon,
  };
  protected readonly qty = qty;
  protected readonly withUnit = withUnit;
  protected readonly money = money;
  protected readonly whereIs = whereIs;
  protected readonly kindTag = kindTag;
  protected readonly kindTone = KIND_TONE;
  protected readonly itemIcon = itemIcon;

  protected readonly q = signal('');
  protected readonly kind = signal<Kind>('');
  protected readonly category = signal('');
  protected readonly filter = signal<Filter>('');
  protected readonly page = signal(1);
  protected readonly menu = signal<string | null>(null);
  protected readonly moving = signal<{ item: ArticleRow; mode: 'transfer' | 'adjust' } | null>(null);

  protected readonly list = rxResource({
    params: () => ({
      q: this.q().trim(), tipo: this.kind() || 'taller', categoria: this.category(), filtro: this.filter(), pagina: this.page(), v: this.state.version(),
    }),
    stream: ({ params }) => this.api.articles(params),
  });
  protected readonly rows = computed(() => (this.list.hasValue() ? this.list.value().items : []));
  protected readonly summary = computed(() => (this.state.summary.hasValue() ? this.state.summary.value() : null));
  protected readonly pages = computed(() => (this.list.hasValue() ? Math.ceil(this.list.value().total / this.list.value().tamano) : 1));

  protected readonly alert = computed(() => {
    const s = this.summary();
    if (!s || (!s.bajoMinimo && !s.ordenesEsperandoRepuesto.length)) return null;
    const parts: string[] = [];
    if (s.bajoMinimo) parts.push(`${s.bajoMinimo} ${s.bajoMinimo === 1 ? 'artículo está' : 'artículos están'} bajo el mínimo.`);
    const waiting = s.ordenesEsperandoRepuesto[0];
    if (waiting) {
      const what = waiting.nota?.match(/«([^»]+)»/)?.[1];
      parts.push(`La orden ${waiting.codigo} espera ${what ? `«${what}»` : 'un repuesto'} (sin stock)` +
        (s.ordenesEsperandoRepuesto.length > 1 ? ` y ${s.ordenesEsperandoRepuesto.length - 1} más.` : '.'));
    }
    return parts.join(' ');
  });

  protected setFilter(value: Filter): void {
    this.filter.set(this.filter() === value ? '' : value);
    this.page.set(1);
  }

  protected setKind(value: Kind): void {
    this.kind.set(value);
    this.page.set(1);
  }

  protected meter(item: ArticleRow): { pct: number; tone: string } {
    const min = item.stockMinimo || 1;
    const pct = Math.max(0, Math.min(100, (item.stock / (min * 2)) * 100));
    const tone = item.stock <= 0 || item.stock < min * 0.5 ? 'red' : item.stock < min ? 'amber' : 'green';
    return { pct, tone };
  }

  protected toggleMenu(id: string, event: Event): void {
    event.stopPropagation();
    this.menu.set(this.menu() === id ? null : id);
  }

  protected movements(item: ArticleRow): void {
    this.menu.set(null);
    void this.router.navigate(['/app/inventario/movimientos'], { queryParams: { articulo: item.id } });
  }

  protected async deactivate(item: ArticleRow): Promise<void> {
    this.menu.set(null);
    const answer = await this.confirm.confirm({
      title: 'Desactivar artículo',
      message: `«${item.nombre}» dejará de aparecer en las búsquedas y en el inventario activo. Su historial se conserva.`,
      tone: 'warning', confirmText: 'Desactivar',
    });
    if (answer !== 'confirm') return;
    try {
      await firstValueFrom(this.api.setActive(item.id, false));
      this.toaster.show('Artículo desactivado.');
      this.state.changed();
    } catch (e) {
      this.toaster.show(errorText(e), 'err');
    }
  }

  /** «Crear pedido al proveedor»: lista de agotados y bajo el mínimo con la cantidad sugerida, para Excel. */
  protected async exportOrder(): Promise<void> {
    try {
      const page = await firstValueFrom(this.api.articles({ tipo: 'taller', filtro: 'bajoMinimo' }));
      downloadCsv('pedido-sugerido.csv', ['Código', 'Artículo', 'Proveedor', 'Stock', 'Mínimo', 'Pedir', 'Órdenes esperando'],
        page.items.map((a) => [a.codigo, a.nombre, a.proveedor ?? '', a.stock, a.stockMinimo,
          Math.max(a.stockMinimo * 2 - a.stock, a.stockMinimo - a.stock), a.ordenesEsperando.join(', ')]));
      this.toaster.show(`Pedido sugerido con ${page.items.length} artículos descargado.`);
    } catch (e) {
      this.toaster.show(errorText(e, 'No se pudo preparar el pedido.'), 'err');
    }
  }
}
