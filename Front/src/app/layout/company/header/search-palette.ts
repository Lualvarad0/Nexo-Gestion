import { HttpClient } from '@angular/common/http';
import { Dialog, type DialogRef } from '@angular/cdk/dialog';
import { Overlay } from '@angular/cdk/overlay';
import { BreakpointObserver } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, DestroyRef, TemplateRef, afterNextRender, computed, effect, inject, linkedSignal, output, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { LucideDynamicIcon } from '@lucide/angular';
import { Router } from '@angular/router';
import { switchMap, timer } from 'rxjs';
import { AuthStore } from '../../../core/auth/auth-store';
import { canManageTechnicalSettings } from '../../../core/auth/guards';
import { ICONS } from '../../../shared/icons';
import { SERVICE_STATUS } from '../../../shared/labels';
import type { ServiceStatus } from '../../../interfaces/service';
import { SidebarData } from '../sidebar/sidebar-data';

const FILTERS = [
  { value: 'todo', label: 'Todo' }, { value: 'ordenes', label: 'Órdenes' },
  { value: 'clientes', label: 'Clientes' }, { value: 'equipos', label: 'Equipos por serie' },
  { value: 'inventario', label: 'Inventario' }, { value: 'visitas', label: 'Visitas' },
] as const;
const GROUPS = [
  { value: 'exacta', label: 'Coincidencia exacta' }, { value: 'recientes', label: 'Recientes' },
  ...FILTERS.slice(1), { value: 'acciones', label: 'Acciones' }, { value: 'destinos', label: 'Ir a' },
] as const;
type Filter = typeof FILTERS[number]['value'];
type Group = Filter | 'exacta' | 'recientes' | 'acciones' | 'destinos';
interface SearchHit {
  group: Group;
  title: string;
  detail?: string;
  route: string;
  status?: ServiceStatus;
  exact?: string;
  query?: Record<string, string>;
  filter?: Filter;
}
interface SearchResponse {
  items: SearchHit[];
  exactCustomer: boolean;
  totals?: Partial<Record<Filter, number>>;
}
const normalized = (value: string) => value.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase();
const statusTones: Record<ServiceStatus, string> = {
  Received: 'blue', Diagnosing: 'blue', PendingApproval: 'amber',
  Repairing: 'violet', ReadyForDelivery: 'green', Delivered: 'teal',
};

@Component({
  selector: 'nx-search-palette',
  imports: [LucideDynamicIcon],
  templateUrl: './search-palette.html',
  styleUrl: './search-palette.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SearchPalette {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly sidebar = inject(SidebarData);
  private readonly dialog = inject(Dialog);
  private readonly overlay = inject(Overlay);
  private readonly breakpoints = inject(BreakpointObserver);
  private readonly panel = viewChild.required<TemplateRef<unknown>>('panel');
  private ref?: DialogRef;
  readonly closed = output<void>();
  protected readonly icons = ICONS;
  protected readonly statuses = SERVICE_STATUS;
  protected readonly tones = statusTones;
  protected readonly query = signal('');
  private readonly pendingEnter = signal('');
  protected readonly term = computed(() => this.query().trim());
  protected readonly type = signal<Filter>('todo');
  protected readonly results = rxResource({
    params: () => this.term() && this.auth.workspace() ? { q: this.term(), tipo: this.type() } : undefined,
    stream: ({ params }) => timer(200).pipe(switchMap(() => this.http.get<SearchResponse>('/api/busqueda', { params }))),
  });
  protected readonly result = computed(() => this.results.hasValue() ? this.results.value() : null);
  protected readonly count = computed(() => this.result()?.totals?.[this.type()] ?? this.result()?.items.length ?? 0);
  protected readonly filters = computed(() => {
    const totals = this.result()?.totals;
    return FILTERS.filter(item => item.value === 'todo' || item.value === this.type() || !totals || totals[item.value]);
  });
  private readonly rows = computed(() => {
    const result = this.result();
    const term = this.term();
    const hits = result?.items ?? [];
    const exact = hits.find(hit => hit.exact || (hit.group === 'ordenes' &&
      normalized(hit.title.split(' · ')[0]) === normalized(term)));
    const rows: SearchHit[] = hits.filter(hit => hit !== exact);
    if (exact) rows.unshift({ ...exact, group: 'exacta', exact: exact.exact ?? 'Código' });
    if (!term) rows.push(...this.sidebar.recent().slice(0, 5).map(item => ({
      group: 'recientes' as const, title: item.label, route: item.route,
    })));
    if (!term && this.auth.can('Service', 'Create')) {
      rows.push({ group: 'acciones', title: 'Equipo recibido', detail: 'N', route: '/app/servicio-tecnico/recepcion' },
        { group: 'acciones', title: 'Servicio en sitio', route: '/app/servicio-tecnico/en-sitio' });
    }
    if (term && result && !hits.length && /^[\w-]{4,}$/u.test(term) && this.auth.can('Service', 'Create')) {
      rows.push({ group: 'acciones', title: 'Registrar equipo con serie «' + term + '»',
        route: '/app/servicio-tecnico/recepcion', query: { serie: term } });
    }
    if ((!term || (result && !result.exactCustomer && !hits.length)) && this.auth.can('Customers', 'Create')) {
      rows.push({ group: 'acciones', title: term ? 'Crear cliente «' + term + '»' : 'Nuevo cliente',
        route: '/app/clientes/nuevo', query: { nuevo: term } });
    }
    if (!term && this.auth.can('Visits', 'Create')) {
      rows.push({ group: 'acciones', title: 'Agendar visita', route: '/app/visitas/agenda', query: { nueva: 'true' } });
    }
    if (!term) {
      if (this.auth.can('Home')) rows.push({ group: 'destinos', title: 'Inicio', route: '/app/inicio' });
      if (this.auth.can('Service')) rows.push({ group: 'destinos', title: 'Servicio técnico', route: '/app/servicio-tecnico' });
      if (this.auth.can('Customers')) rows.push({ group: 'destinos', title: 'Clientes', route: '/app/clientes' });
      if (this.auth.can('Inventory')) rows.push({ group: 'destinos', title: 'Inventario', route: '/app/inventario' });
      if (this.auth.can('Visits') || this.auth.can('Service')) rows.push({ group: 'destinos', title: 'Visitas en sitio', route: '/app/visitas' });
      if (canManageTechnicalSettings(this.auth)) rows.push({ group: 'destinos', title: 'Configuración', route: '/app/configuracion/servicio-tecnico' });
    }
    return GROUPS.flatMap(group => {
      const entries = rows.filter(row => group.value === row.group);
      const filter = FILTERS.find(item => item.value === group.value);
      const total = filter && result?.totals?.[filter.value];
      if (this.type() === 'todo' && filter && total && total > 4) {
        entries.push({ group: filter.value, title: `Ver los ${total} resultados en ${filter.label}`, route: '', filter: filter.value });
      }
      return entries;
    });
  });
  protected readonly groups = computed(() => GROUPS.map(group => ({
    ...group, items: this.rows().map((row, index) => ({ row, index })).filter(entry => entry.row.group === group.value),
  })).filter(group => group.items.length));
  protected readonly active = linkedSignal({ source: this.rows, computation: () => 0 });
  protected readonly activeId = computed(() => this.rows().length ? 'command-row-' + this.active() : null);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.close());
    effect(() => {
      if (!this.pendingEnter() || this.pendingEnter() !== this.term() || this.results.isLoading()) return;
      const hit = this.rows().find(row => row.group === 'exacta');
      this.pendingEnter.set('');
      if (hit) this.choose(hit);
    });
    afterNextRender(() => this.open());
  }

  open(): void {
    if (this.ref) return;
    const mobile = this.breakpoints.isMatched('(max-width: 767px)');
    this.ref = this.dialog.open(this.panel(), {
      ariaLabel: 'Búsqueda global', ariaModal: true, autoFocus: 'input', restoreFocus: true,
      width: mobile ? '100vw' : 'min(660px, calc(100vw - 2rem))', maxWidth: '100vw',
      positionStrategy: this.overlay.position().global().centerHorizontally().top(mobile ? '0' : '12vh'),
    });
    this.ref.closed.subscribe(() => {
      this.ref = undefined;
      this.closed.emit();
    });
  }

  protected close(): void { this.ref?.close(); }

  protected search(value: string): void {
    this.pendingEnter.set('');
    if (!value.trim()) this.type.set('todo');
    this.query.set(value);
  }

  protected choose(row: SearchHit): void {
    if (row.filter) {
      this.type.set(row.filter);
      return;
    }
    const target = row.query ? this.router.createUrlTree([row.route], { queryParams: row.query }) : this.router.parseUrl(row.route);
    if (!['acciones', 'destinos'].includes(row.group)) {
      this.sidebar.remember({ route: this.router.serializeUrl(target), label: row.title });
    }
    this.close();
    void this.router.navigateByUrl(target);
  }

  protected handleKey(event: KeyboardEvent): void {
    const filters = this.filters();
    if (event.key === 'Tab' && this.term() && filters.length > 1 &&
      !this.breakpoints.isMatched('(max-width: 767px)')) {
      event.preventDefault();
      const current = filters.findIndex(filter => filter.value === this.type());
      const move = event.shiftKey ? -1 : 1;
      this.type.set(filters[(current + move + filters.length) % filters.length].value);
      return;
    }
    const rows = this.rows();
    if (event.key === 'Enter') {
      event.preventDefault();
      if (this.results.isLoading()) this.pendingEnter.set(this.term());
      else if (rows.length) this.choose(rows[this.active()]);
    } else if (rows.length && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) {
      event.preventDefault();
      const step = event.key === 'ArrowDown' ? 1 : -1;
      this.active.update(index => (index + step + rows.length) % rows.length);
      document.getElementById(this.activeId() ?? '')?.scrollIntoView({ block: 'nearest' });
    }
  }

  protected highlight(value: string): { text: string; match: boolean }[] {
    const term = normalized(this.term());
    if (!term) return [{ text: value, match: false }];
    const lower = normalized(value);
    const at = lower.indexOf(term);
    if (at < 0) return [{ text: value, match: false }];
    return [
      { text: value.slice(0, at), match: false },
      { text: value.slice(at, at + term.length), match: true },
      { text: value.slice(at + term.length), match: false },
    ];
  }
}
