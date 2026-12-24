import { ResponsiveTable, accumulatePages, injectMobileList, LoadMore, MobileFilters, ListSearch, FiltersExtra } from '../../shared/responsive';
import { CustomerVerification } from './customer-verification';
import { DatePipe, isPlatformBrowser } from '@angular/common';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, ElementRef, untracked, Injector, PLATFORM_ID, afterNextRender,
  computed, effect, inject, input, linkedSignal, signal, viewChild } from '@angular/core';
import { rxResource, takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideDownload, LucideDynamicIcon, LucideMessageCircle, LucideUpload } from '@lucide/angular';
import { Subject, debounceTime, firstValueFrom } from 'rxjs';
import { DirectoryApi, type DirectoryCreate, type DirectoryFilter, type DirectoryItem, type DirectoryOrder,
  type DirectoryQuery } from '../../api/customers/directory-api';
import { AuthStore } from '../../core/auth/auth-store';
import { ServiceCustomersApi } from '../../api/customers';
import { SidebarData } from '../../layout/company/sidebar/sidebar-data';
import { customerLocation } from './customer-location';
import { ICONS } from '../../shared/icons';
import { SERVICE_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, StatusBadge, Toaster } from '../../shared/ui';
import { CustomerDrawer, type DirectoryEdit } from './customer-drawer';
import { DirectoryImportDialog } from './directory-import';
import { ORDER_TONES, apiMessage, avatarTone, initials, relativeDate, saveWorkbook, whatsapp } from './directory-lookups';

const SIZES = [10, 25, 50];
const SORTS: readonly { id: DirectoryOrder; label: string }[] = [
  { id: 'az', label: 'Nombre A–Z' }, { id: 'za', label: 'Nombre Z–A' },
  { id: 'servicio', label: 'Último servicio' }, { id: 'recientes', label: 'Más recientes' },
];
const TYPES = [{ id: 'todos', label: 'Todos' }, { id: 'personas', label: 'Personas' }, { id: 'empresas', label: 'Empresas' }] as const;
const METRICS = [
  { filter: 'total', key: 'total', label: 'Total de clientes', tone: 'blue', icon: ICONS.users },
  { filter: 'taller', key: 'conEquiposEnTaller', label: 'Con equipos en taller', tone: 'amber', icon: ICONS.wrench },
  { filter: 'nuevos', key: 'nuevosMes', label: 'Nuevos este mes', tone: 'green', icon: ICONS.plus },
  { filter: 'sincontacto', key: 'sinContacto', label: 'Sin datos de contacto', tone: 'red', icon: ICONS.phone },
] as const;
const SIZE_KEY = 'nexo.service-directory.page-size';

@Component({
  selector: 'nx-service-customers-page',
  imports: [ResponsiveTable, LoadMore, MobileFilters, ListSearch, FiltersExtra, CustomerVerification, CdkMenu, CdkMenuItem, CdkMenuTrigger, DatePipe, FormsModule, RouterLink,
    LucideDynamicIcon, EmptyState, Modal, CustomerDrawer, DirectoryImportDialog],
  templateUrl: './service-customers-page.html',
  styleUrls: ['./directory-presentation.css', './service-customers-page.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown)': 'shortcut($event)' },
})
export class ServiceCustomersPage {
  protected readonly compactList=injectMobileList();
  protected readonly mobileRows=accumulatePages(()=>{
    const chunk=this.customers.value();
    return chunk && {items:chunk.items, first:chunk.pagina===1};
  });

  private readonly api = inject(DirectoryApi);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly injector = inject(Injector);
  private readonly toaster = inject(Toaster);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly searchField = viewChild<ElementRef<HTMLInputElement>>('searchField');
  private readonly params = toSignal(this.route.queryParamMap, { initialValue: this.route.snapshot.queryParamMap });
  private readonly searches = new Subject<{ text: string; original: string }>();
  private readonly defaultSize = this.savedSize();
  private readonly tenant = computed(() => this.auth.workspace()?.id);
  private focusAfterClose: HTMLElement | null = null;

  protected readonly icons = { ...ICONS, upload: LucideUpload.icon, download: LucideDownload.icon, whatsapp: LucideMessageCircle.icon };
  protected readonly statuses = SERVICE_STATUS;
  protected readonly tones = ORDER_TONES;
  protected readonly initials = initials;
  protected readonly avatarTone = avatarTone;
  protected readonly relativeDate = relativeDate;
  protected readonly whatsapp = whatsapp;
  protected readonly sorts = SORTS;
  protected readonly types = TYPES;
  protected readonly sizes = SIZES;
  protected readonly metrics = METRICS;
  protected readonly skeleton = Array.from({ length: 6 }, (_, i) => i);
  protected readonly canExport = this.auth.includes('FullExport');
  protected readonly canCreate = computed(() => this.auth.can('Service', 'Create'));
  protected readonly canEdit = computed(() => this.auth.can('Service', 'Edit'));
  protected readonly customerId = computed(() => this.params().get('cliente'));
  protected readonly editTarget = signal<DirectoryEdit | null>(null);
  protected readonly showOrders = signal(false);
  protected readonly importing = signal(false);
  protected readonly exporting = signal(false);
  protected readonly createDraft = signal<DirectoryCreate | null>(null);
  protected readonly deactivateTarget = signal<DirectoryItem | null>(null);
  protected readonly busy = signal(false);
  protected readonly actionError = signal('');
  protected readonly request = computed<DirectoryQuery>(() => {
    const params = this.params();
    const tipo = params.get('tipo') ?? 'todos';
    const filtro = params.get('filtro') ?? '';
    const orden = params.get('orden') ?? 'az';
    const pagina = Number(params.get('pagina'));
    const tamano = Number(params.get('tamano'));
    return {
      q: (params.get('q') ?? '').slice(0, 160),
      tipo: TYPES.find(item => item.id === tipo)?.id ?? 'todos',
      filtro: filtro === 'incompletos' || filtro === 'sinwhatsapp' ? filtro : METRICS.find(item => item.filter === filtro)?.filter ?? '',
      orden: SORTS.find(item => item.id === orden)?.id ?? 'az',
      pagina: Number.isSafeInteger(pagina) && pagina > 0 ? pagina : 1,
      tamano: SIZES.includes(tamano) ? tamano : this.defaultSize,
    };
  }, { equal: (a, b) => a.q === b.q && a.tipo === b.tipo && a.filtro === b.filtro &&
    a.orden === b.orden && a.pagina === b.pagina && a.tamano === b.tamano });
  protected readonly search = linkedSignal(() => this.request().q);
  protected readonly summary = rxResource({ params: this.tenant, stream: () => this.api.summary() });
  protected readonly customers = rxResource({
    params: () => this.tenant() ? { query: this.request(), tenant: this.tenant() } : undefined,
    stream: ({ params }) => this.api.list(params.query),
  });

  protected readonly pages = computed(() => {
    if (!this.customers.hasValue()) return [];
    const result = this.customers.value();
    const total = Math.ceil(result.total / result.tamano);
    if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
    const center = Math.max(3, Math.min(result.pagina, total - 2));
    return [1, ...(center > 3 ? ['start'] : []), center - 1, center, center + 1,
      ...(center < total - 2 ? ['end'] : []), total] as const;
  });

  constructor() {
    afterNextRender(() => {
      const params = this.params();
      const current = this.request();
      if (params.get('tipo') === current.tipo && params.get('orden') === current.orden &&
          params.get('pagina') === String(current.pagina) && params.get('tamano') === String(current.tamano)) return;
      void this.router.navigate([], { relativeTo: this.route, queryParamsHandling: 'merge', replaceUrl: true,
        queryParams: { tipo: current.tipo, orden: current.orden, pagina: current.pagina, tamano: current.tamano } });
    });
    this.searches.pipe(debounceTime(300), takeUntilDestroyed()).subscribe(({ text, original }) => {
      if (text !== this.search() || original !== this.request().q || text.trim() === original) return;
      this.navigate({ q: text.trim() || null, pagina: 1 });
    });
    effect(() => {
      if (!this.customers.hasValue()) return;
      const pagina = this.customers.value().pagina;
      if (pagina !== this.request().pagina) {
        void this.router.navigate([], { relativeTo: this.route, queryParamsHandling: 'merge',
          queryParams: { pagina }, replaceUrl: true });
      }
    });
    effect(() => {
      const id = this.customerId();
      if (!id) {
        this.editTarget.set(null);
        this.showOrders.set(false);
      }
    });
  }

  protected inputSearch(text: string): void {
    this.search.set(text);
    this.searches.next({ text, original: this.request().q });
  }

  protected shortcut(event: KeyboardEvent): void {
    if (event.key !== '/' || event.ctrlKey || event.metaKey || event.altKey || this.customerId() ||
      this.importing() || this.createDraft() || this.deactivateTarget()) return;
    if (event.target instanceof HTMLElement && event.target.closest('input, textarea, select, [contenteditable], [role="dialog"]')) return;
    event.preventDefault();
    this.searchField()?.nativeElement.focus();
  }

  protected filter(filtro: DirectoryFilter): void {
    this.navigate({ filtro: this.request().filtro === filtro ? null : filtro, pagina: 1 });
  }

  protected navigate(patch: Record<string, unknown>): void {
    void this.router.navigate([], { relativeTo: this.route, queryParamsHandling: 'merge', queryParams: {
      tipo: this.request().tipo, orden: this.request().orden, pagina: this.request().pagina,
      tamano: this.request().tamano, ...patch,
    } });
  }

  protected changeSize(tamano: number): void {
    if (this.browser) {
      try { localStorage.setItem(SIZE_KEY, String(tamano)); } catch { /* Conserva la selección en la URL. */ }
    }
    this.navigate({ tamano, pagina: 1 });
  }

  protected show(customer: DirectoryItem, event: Event | HTMLElement, edit: DirectoryEdit | null = null, orders = false): void {
    const source = event instanceof HTMLElement ? event : event.currentTarget;
    if (source instanceof HTMLElement) {
      this.focusAfterClose = source.closest<HTMLElement>('tr[tabindex]') ?? source;
    }
    this.editTarget.set(edit);
    this.showOrders.set(orders);
    this.navigate({ cliente: customer.id });
  }

  protected rowClick(customer: DirectoryItem, event: MouseEvent): void {
    if (event.target instanceof Element && event.target.closest('button, a')) return;
    this.show(customer, event);
  }

  protected rowKey(customer: DirectoryItem, event: Event): void {
    if (event.target !== event.currentTarget) return;
    event.preventDefault();
    this.show(customer, event);
  }

  protected async closeDrawer(): Promise<void> {
    const trigger = this.focusAfterClose;
    this.focusAfterClose = null;
    await this.router.navigate([], { relativeTo: this.route, queryParamsHandling: 'merge', queryParams: { cliente: null } });
    afterNextRender(() => (trigger?.isConnected ? trigger : this.searchField()?.nativeElement)?.focus(), { injector: this.injector });
  }

  protected startCreate(prefill = ''): void {
    const term = prefill.trim();
    const document = /^\d+$/.test(term);
    this.actionError.set('');
    this.createDraft.set({ nombre: document ? '' : term.slice(0, 160), identificacion: document ? term.slice(0, 13) : '',
      tipo: document && term.length === 13 && /[69]/.test(term[2]) ? 'Legal' : 'Natural',
      telefono: '', correo: '', direccion: '' });
  }

  protected async create(): Promise<void> {
    const draft = this.createDraft();
    if (!draft || this.busy()) return;
    this.busy.set(true);
    this.actionError.set('');
    try {
      const id = await firstValueFrom(this.api.create(draft));
      this.createDraft.set(null);
      this.reload();
      this.navigate({ cliente: id });
      this.toaster.show('Cliente registrado.');
    } catch (error) {
      this.actionError.set(apiMessage(error, 'No se pudo registrar el cliente.'));
    } finally { this.busy.set(false); }
  }

  protected requestDeactivate(customer: DirectoryItem): void {
    this.actionError.set('');
    this.deactivateTarget.set(customer);
  }

  protected async deactivate(): Promise<void> {
    const customer = this.deactivateTarget();
    if (!customer || this.busy()) return;
    this.busy.set(true);
    this.actionError.set('');
    try {
      await firstValueFrom(this.api.deactivate(customer.id));
      this.deactivateTarget.set(null);
      this.reload();
      this.toaster.show('Cliente desactivado.');
    } catch (error) {
      this.actionError.set(apiMessage(error, 'No se pudo desactivar el cliente.'));
    } finally { this.busy.set(false); }
  }

  protected async copyIdentification(value: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(value);
      this.toaster.show('Identificación copiada.');
    } catch { this.toaster.show('No se pudo copiar la identificación.', 'err'); }
  }

  protected async export(): Promise<void> {
    if (this.exporting()) return;
    this.exporting.set(true);
    try { saveWorkbook(await firstValueFrom(this.api.export(this.request())), 'clientes.xlsx'); }
    catch (error) { this.toaster.show(apiMessage(error, 'No se pudo exportar el directorio.'), 'err'); }
    finally { this.exporting.set(false); }
  }

  protected reload(): void {
    this.customers.reload();
    this.summary.reload();
  }

  private savedSize(): number {
    if (!this.browser) return 10;
    try {
      const value = Number(localStorage.getItem(SIZE_KEY));
      return SIZES.includes(value) ? value : 10;
    } catch { return 10; }
  }
}


@Component({
  selector: 'nx-service-customer-page',
  imports: [ResponsiveTable, EmptyState, LoadError, Loading, RouterLink, DatePipe, LucideDynamicIcon, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './service-customer-page.html',
})
export class ServiceCustomerPage {
  private readonly api = inject(ServiceCustomersApi);
  protected readonly icons = ICONS;
  protected readonly statuses = SERVICE_STATUS;
  protected readonly location = computed(() => {
    if (!this.history.hasValue()) return null;
    const { address, customer } = this.history.value();
    return customerLocation(address, customer.city);
  });
  readonly id = input.required<string>();
  protected readonly history = rxResource({ params: () => this.id(), stream: ({ params }) => this.api.get(params) });
  constructor() {
    const sidebar = inject(SidebarData);
    effect(() => {
      if (!this.history.hasValue()) return;
      const item = this.history.value();
      const route = '/app/clientes-servicio/' + this.id();
      untracked(() => sidebar.remember({ route, label: item.customer.name }));
    });
  }
}
