import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, model, signal } from '@angular/core';
import { rxResource, toObservable, toSignal } from '@angular/core/rxjs-interop';
import {
  LucideBot, LucideFunnelX, LucideTriangleExclamationPoint, LucideBuildingComplex, LucideCalendarDays, LucideDynamicIcon, LucideGlobe, LucideMessageSquareText, LucideOctagonExclamationPoint,
  LucideRows2, LucideRows3, LucideSearch, LucideUserRound,
} from '@lucide/angular';
import { debounceTime, firstValueFrom } from 'rxjs';
import { AuthStore } from '../../../core/auth/auth-store';
import { Toaster } from '../../../shared/toaster';
import { AUDIT_CATEGORIES, AuditApi, dayKey, dayTitle, daysAgo, iconOf, lookOf, resultTone, timeOf, type AuditFilters, type AuditItem } from './audit-data';
import { AuditDetail } from './audit-detail';
import { DateRangeField } from '../../../shared/date';

/** Historial de acciones: filtros, lista agrupada por día y panel de detalle. También se usa dentro de la ficha de cada empresa. */
@Component({
  selector: 'nx-audit-history',
  imports: [DateRangeField, LucideDynamicIcon, AuditDetail],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./audit-base.css', './audit-history.css'],
  templateUrl: './audit-history.html',
})
export class AuditHistory {
  private readonly api = inject(AuditApi);
  private readonly toaster = inject(Toaster);

  /** Empresa fija: oculta el filtro de empresa. */
  readonly empresa = input<string>();
  /** Días que abarca. Sin valor, todo el registro. */
  readonly dias = input<number>();
  /** Al cambiar, se vuelve a pedir la primera página. */
  readonly version = input(0);
  readonly category = model('todas');
  readonly search = signal('');
  readonly person = signal('');
  readonly company = linkedSignal(() => this.empresa() ?? '');
  readonly hideAutomatic = signal(false);
  readonly from = signal('');
  readonly to = signal('');
  protected readonly compact = signal(inject(AuthStore).session()?.rules?.preferences?.compact ?? false);
  protected readonly opened = signal<string | null>(null);

  protected readonly icons = {
    search: LucideSearch.icon, user: LucideUserRound.icon, building: LucideBuildingComplex.icon, detailed: LucideRows2.icon, compact: LucideRows3.icon,
    calendar: LucideCalendarDays.icon, globe: LucideGlobe.icon, bot: LucideBot.icon, message: LucideMessageSquareText.icon, alert: LucideOctagonExclamationPoint.icon,
    noMatch: LucideFunnelX.icon, warning: LucideTriangleExclamationPoint.icon,
  };
  protected readonly chips = [
    { key: 'todas', label: 'Todo', icon: null }, ...AUDIT_CATEGORIES.map((c) => ({ key: c.key, label: c.label, icon: c.icon })),
    { key: 'sensibles', label: 'Solo sensibles', icon: this.icons.alert },
  ];
  protected readonly look = lookOf;
  protected readonly icon = iconOf;
  protected readonly tone = resultTone;
  protected readonly time = timeOf;

  private readonly auth = inject(AuthStore);
  private readonly text = toSignal(toObservable(this.search).pipe(debounceTime(300)), { initialValue: '' });

  /** Filtros vigentes. La exportación usa estos mismos. */
  readonly filters = computed<AuditFilters>(() => {
    const [days, category] = [this.dias(), this.category()];
    return {
      texto: this.text().trim() || undefined, desde: this.from() || (days && !this.to() ? daysAgo(days - 1) : undefined), hasta: this.to() || undefined, persona: this.person() || undefined, empresa: this.company() || undefined,
      categoria: category === 'todas' || category === 'sensibles' ? undefined : category, sensibles: category === 'sensibles', ocultarAutomaticas: this.hideAutomatic(),
      ocultarPruebas: !this.company() && !!this.auth.session()?.rules?.preferences?.hideTestSpaces,
    };
  });

  /** Hay algún filtro puesto en el propio historial, sin contar el periodo del tablero. */
  protected readonly filtered = computed(() => !!(this.text().trim() || this.person() || this.from() || this.to() || this.hideAutomatic()) ||
    this.category() !== 'todas' || this.company() !== (this.empresa() ?? ''));
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly first = rxResource({ params: () => ({ filters: this.filters(), version: this.version() }), stream: ({ params }) => this.api.list(params.filters) });
  /** Lo último que se cargó: evita que la lista parpadee mientras llega la siguiente. */
  protected readonly page = linkedSignal<ReturnType<typeof this.loaded>, ReturnType<typeof this.loaded>>({
    source: () => this.loaded(), computation: (value, previous) => value ?? previous?.value,
  });
  private readonly more = linkedSignal({ source: () => this.page(), computation: () => [] as AuditItem[] });
  protected readonly next = linkedSignal(() => this.page()?.next ?? null);
  protected readonly loadingMore = signal(false);
  protected readonly items = computed(() => [...(this.page()?.items ?? []), ...this.more()]);
  protected readonly days = computed(() => {
    const days: { key: string; title: string; items: AuditItem[] }[] = [];
    for (const item of this.items()) {
      const key = dayKey(item.at);
      if (days.at(-1)?.key !== key) days.push({ key, title: dayTitle(item.at), items: [] });
      days.at(-1)!.items.push(item);
    }
    return days;
  });

  private loaded() { return this.first.hasValue() ? this.first.value() : undefined; }

  protected async loadMore(): Promise<void> {
    const [cursor, page] = [this.next(), this.page()];
    if (!cursor || this.loadingMore()) return;
    this.loadingMore.set(true);
    try {
      const result = await firstValueFrom(this.api.list(this.filters(), cursor));
      if (page !== this.page()) return; // Cambiaron los filtros mientras llegaba.
      this.more.update((items) => [...items, ...result.items]);
      this.next.set(result.next);
    } catch {
      this.toaster.show('No pudimos cargar más registros. Inténtalo de nuevo.', 'err');
    } finally {
      this.loadingMore.set(false);
    }
  }

  clear(): void {
    this.search.set('');
    this.person.set('');
    this.from.set('');
    this.to.set('');
    this.company.set(this.empresa() ?? '');
    this.category.set('todas');
    this.hideAutomatic.set(false);
  }

  protected pickCompany(id: string): void {
    this.clear();
    this.company.set(id);
    this.opened.set(null);
  }
}
