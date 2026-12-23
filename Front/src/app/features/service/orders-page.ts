import { ResponsiveTable, accumulatePages, injectMobileList, LoadMore, MobileFilters, ListSearch } from '../../shared/responsive';
﻿import { CurrencyPipe } from '@angular/common';
import { Dialog, type DialogRef } from '@angular/cdk/dialog';
import { CdkDrag, CdkDropList, CdkDropListGroup, type CdkDragDrop } from '@angular/cdk/drag-drop';
import { Overlay } from '@angular/cdk/overlay';
import { BreakpointObserver } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, inject, linkedSignal, signal, TemplateRef } from '@angular/core';
import { rxResource, takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon, LucideKanban, LucideLaptop, LucideMonitor, LucidePrinter, LucideProjector, LucideRouter,
  LucideBatteryCharging, LucideSmartphone } from '@lucide/angular';
import { firstValueFrom, interval, map } from 'rxjs';
import { ServiceBoardApi, type BoardMovement, type BoardMoved, type BoardOrder, type Requirement } from '../../api/service/service-board-api';
import { AuthStore } from '../../core/auth/auth-store';
import type { ServiceStatus } from '../../interfaces/service';
import { ICONS } from '../../shared/icons';
import { SERVICE_FLOW, SERVICE_STATUS } from '../../shared/labels';

const TONES: Record<ServiceStatus, string> = { Received: 'gray', Diagnosing: 'blue', PendingApproval: 'amber',
  Repairing: 'violet', ReadyForDelivery: 'green', Delivered: 'teal' };
const DEVICE_TYPES = [
  [/laptop/i, LucideLaptop.icon], [/escritorio|monitor/i, LucideMonitor.icon], [/impresora/i, LucidePrinter.icon],
  [/router|switch|red/i, LucideRouter.icon], [/ups/i, LucideBatteryCharging.icon], [/proyector/i, LucideProjector.icon],
  [/celular|tablet/i, LucideSmartphone.icon],
] as const;
const VIEWS = ['bandeja', 'lista'] as const;
type View = (typeof VIEWS)[number];
const FIELDS = [
  { key: 'codigo', label: 'Orden' }, { key: 'equipo', label: 'Equipo' }, { key: 'cliente', label: 'Cliente' },
  { key: 'falla', label: 'Falla reportada' }, { key: 'estado', label: 'Estado' }, { key: 'edad', label: 'En estado' },
  { key: 'tecnico', label: 'Técnico' },
];
const ACTIONS: Record<Requirement, string> = { presupuesto: 'Enviar presupuesto', informe: 'Informe técnico', entrega: 'Registrar entrega' };

export function deviceIcon(type: string) { return DEVICE_TYPES.find(([pattern]) => pattern.test(type))?.[1] ?? ICONS.box; }

@Component({
  selector: 'nx-orders-page',
  imports: [ResponsiveTable, LoadMore, MobileFilters, ListSearch, RouterLink, FormsModule, LucideDynamicIcon, CdkDropListGroup, CdkDropList, CdkDrag, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './orders-page.html',
  styleUrls: ['./service-form.css', './orders-page.css'],
})
export class OrdersPage {
  protected readonly compactList=injectMobileList();
  protected readonly mobileRows=accumulatePages(()=>{
    const chunk=this.list.value();
    return chunk && {items:chunk.items, first:chunk.pagina===1};
  });

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(ServiceBoardApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dialog = inject(Dialog);
  private readonly overlay = inject(Overlay);
  private readonly destroy = inject(DestroyRef);
  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly mobile = toSignal(inject(BreakpointObserver).observe('(max-width: 767px)').pipe(map(x => x.matches)), { initialValue: false });
  protected readonly states = SERVICE_FLOW;
  protected readonly info = SERVICE_STATUS;
  protected readonly tones = TONES;
  protected readonly icons = { ...ICONS, board: LucideKanban.icon };
  protected readonly fields = FIELDS;
  protected readonly device = deviceIcon;
  protected readonly actions = ACTIONS;
  protected readonly search = linkedSignal(() => this.params().get('q') ?? '');
  protected readonly technician = computed(() => this.params().get('tecnicoId') ??
    (this.params().get('mias') === 'true' ? this.auth.user()?.id ?? '' : ''));
  protected readonly priority = computed(() => this.params().get('prioridad') ?? '');
  protected readonly sort = computed(() => this.params().get('orden') || 'edad');
  protected readonly statusFilter = computed(() => this.params().get('estado') ?? this.route.snapshot.data['estado'] ?? '');
  protected readonly filterLabel = computed(() => SERVICE_STATUS[this.statusFilter() as ServiceStatus]?.label ?? 'Estado');
  protected readonly view = computed<View>(() => {
    const input = this.params().get('vista');
    if (this.mobile()) return input === 'lista' ? 'lista' : 'bandeja';
    if (VIEWS.includes(input as View)) return input as View;
    if (this.statusFilter()) return 'lista';
    try { return localStorage.getItem('nexo.servicio.vista') === 'lista' ? 'lista' : 'bandeja'; } catch { return 'bandeja'; }
  });
  private readonly filters = computed(() => ({ q: this.params().get('q') ?? '', tecnicoId: this.technician(), prioridad: this.priority(), sucursalId: this.params().get('sucursalId') ?? '' }));
  protected readonly board = rxResource({ params: this.filters, stream: ({ params }) => this.api.board(params) });
  protected readonly list = rxResource({
    params: () => this.view() === 'lista' ? { filters: this.filters(), status: this.statusFilter(), sort: this.sort(),
      page: Number(this.params().get('pagina')) || 1 } : undefined,
    stream: ({ params }) => this.api.list(params.filters, params.status, params.sort, params.page),
  });
  protected readonly matrix = rxResource({ stream: () => this.api.transitions() });
  protected readonly config = computed(() => this.board.hasValue() ? this.board.value().configuracion :
    { umbralAmbarDias: 3, umbralRojoDias: 7, garantiaDiasDefault: 30, permiteRepararSinAprobacion: false });
  private readonly overrides = signal(new Map<string, BoardOrder>());
  protected readonly columns = computed(() => {
    const records = this.board.hasValue() ? this.board.value().columnas.flatMap(c => c.items) : [];
    const orders = new Map(records.map(o => [o.id, o]));
    for (const [id, order] of this.overrides()) orders.set(id, order);
    return this.states.map(estado => {
      const items = [...orders.values()].filter(o => o.estado === estado).sort((a, b) => estado === 'Delivered'
        ? b.estadoDesde.localeCompare(a.estadoDesde)
        : Number(b.urgente) - Number(a.urgente) || a.estadoDesde.localeCompare(b.estadoDesde));
      return { estado, items, total: items.length, atrasadas: estado === 'Delivered' ? 0 : items.filter(o => o.diasEnEstado >= this.config().umbralAmbarDias).length,
        criticas: estado === 'Delivered' ? 0 : items.filter(o => o.diasEnEstado >= this.config().umbralRojoDias).length };
    });
  });
  protected readonly open = computed(() => this.columns().reduce((sum, c) => sum + (c.estado === 'Delivered' ? 0 : c.total), 0));
  protected readonly late = computed(() => this.columns().reduce((sum, c) => sum + c.atrasadas, 0));
  protected readonly active = linkedSignal({
    source: () => {
      const filter = this.statusFilter() as ServiceStatus;
      if (this.states.includes(filter)) return filter;
      return this.board.hasValue() ? this.columns().reduce((chosen, col) => col.atrasadas > chosen.atrasadas ? col : chosen).estado : null;
    },
    computation: (preferred, previous): ServiceStatus => this.statusFilter() && preferred
      ? preferred : previous?.source ? previous.value : preferred ?? 'Received',
  });
  protected readonly editable = computed(() => this.auth.can('Service', 'Edit'));
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly notification = signal<{ move: BoardMoved; text: string } | null>(null);
  protected readonly selected = signal<BoardOrder | null>(null);
  protected readonly destination = signal<ServiceStatus | null>(null);
  protected readonly requirement = signal<Requirement | null>(null);
  protected readonly attempted = signal(false);
  protected readonly modalError = signal('');
  protected form = { amount: '', detail: '', warranty: 0, receiver: '', document: '', payment: '' };
  private modal?: DialogRef;
  private searchTimeout?: ReturnType<typeof setTimeout>;
  private notificationTimeout?: ReturnType<typeof setTimeout>;

  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    afterNextRender(() => {
      const main = host.closest('main');
      if (!main) return;
      const updateHeight = () => {
        const viewport = document.documentElement.clientHeight;
        const offset = host.getBoundingClientRect().top + window.scrollY;
        const padding = parseFloat(getComputedStyle(main).paddingBottom) || 0;
        host.style.setProperty('--service-board-height', Math.max(280, Math.floor(viewport - offset - padding)) + 'px');
      };
      const resize = new ResizeObserver(updateHeight);
      resize.observe(main);
      window.addEventListener('resize', updateHeight);
      updateHeight();
      this.destroy.onDestroy(() => {
        resize.disconnect();
        window.removeEventListener('resize', updateHeight);
      });
    });
    interval(60_000).pipe(takeUntilDestroyed()).subscribe(() => {
      if (document.visibilityState === 'visible' && !this.busy()) this.reload();
    });
    this.destroy.onDestroy(() => { clearTimeout(this.searchTimeout); clearTimeout(this.notificationTimeout); this.modal?.close(); });
  }

  protected setQuery(values: Record<string, string | number | null>): void {
    this.overrides.set(new Map());
    void this.router.navigate([], { relativeTo: this.route, queryParams: values, queryParamsHandling: 'merge' });
  }
  protected searchChanged(value: string): void {
    this.search.set(value);
    clearTimeout(this.searchTimeout);
    this.searchTimeout = setTimeout(() => this.setQuery({ q: value.trim() || null, pagina: null }), 300);
  }
  protected setView(view: View): void {
    try { localStorage.setItem('nexo.servicio.vista', view); } catch { /* La URL conserva la vista elegida. */ }
    this.setQuery({ vista: view, estado: null, pagina: null });
  }
  protected chooseState(state: ServiceStatus, button: HTMLElement): void {
    this.active.set(state);
    button.scrollIntoView({ block: 'nearest', inline: 'center', behavior: 'auto' });
  }
  protected age(order: BoardOrder): string {
    const n = order.diasEnEstado;
    const time = n === 0 ? 'Hoy' : n === 1 ? '1 día' : `${n} días`;
    return order.estado === 'Delivered' ? (n === 0 ? 'Entregado hoy' : 'Entregado hace ' + time) : time;
  }
  protected ageTone(order: BoardOrder): string {
    if (order.estado === 'Delivered') return 'teal';
    return order.diasEnEstado >= this.config().umbralRojoDias ? 'red' : order.diasEnEstado >= this.config().umbralAmbarDias ? 'amber' : 'gray';
  }
  protected equipment(order: BoardOrder): string { return [order.marca, order.modelo].filter(Boolean).join(' ') || order.tipoEquipo; }
  protected initials(name: string): string { return name.trim().split(/\s+/).slice(0, 2).map(word => word[0]).join('').toUpperCase(); }
  protected avatar(id: string): string { return Object.values(TONES)[[...id].reduce((sum, char) => sum + char.charCodeAt(0), 0) % 6]; }
  protected ariaOrder(order: BoardOrder): string {
    return `${order.codigo}, ${this.equipment(order)}, ${order.cliente}, ${this.age(order)} en ${this.info[order.estado].label}`;
  }
  protected detail(order: BoardOrder): void { void this.router.navigate(['/app/servicio/ordenes', order.id]); }
  protected canMove(order: BoardOrder, target: ServiceStatus): boolean { return !this.reason(order, target); }
  protected reason(order: BoardOrder, target: ServiceStatus): string {
    if (target === order.estado) return 'Estado actual';
    if (!this.matrix.hasValue() || !this.matrix.value()[order.estado]?.some(t => t.hacia === target)) return 'Transición no disponible desde este estado';
    if (order.estado === 'PendingApproval' && target === 'Repairing' && order.estadoPresupuesto !== 'Aprobado') return 'Requiere presupuesto aprobado';
    if (order.estado === 'PendingApproval' && target === 'ReadyForDelivery' && order.estadoPresupuesto !== 'Rechazado') return 'Requiere presupuesto rechazado';
    if (order.estado === 'Diagnosing' && target === 'Repairing' && !this.config().permiteRepararSinAprobacion && !(order.monto === 0 && order.garantiaAplicable))
      return 'Requiere aprobación o reparación sin costo por garantía';
    return '';
  }
  protected readonly canEnter = (drag: CdkDrag<BoardOrder>, drop: CdkDropList<ServiceStatus>): boolean =>
    this.editable() && this.canMove(drag.data, drop.data);
  protected needs(order: BoardOrder, state: ServiceStatus): Requirement | null {
    return (this.matrix.hasValue() ? this.matrix.value()[order.estado]?.find(t => t.hacia === state)?.requiere : null) ?? null;
  }
  protected dropped(event: CdkDragDrop<ServiceStatus, ServiceStatus, BoardOrder>, sheet: TemplateRef<unknown>): void {
    if (event.previousContainer === event.container) return;
    this.chooseMove(event.item.data, event.container.data, sheet);
  }
  private show(template: TemplateRef<unknown>, title: string): void {
    this.modal = this.dialog.open(template, { ariaLabel: title, restoreFocus: true, autoFocus: 'first-tabbable',
      positionStrategy: this.mobile() ? this.overlay.position().global().centerHorizontally().bottom() : undefined,
      panelClass: 'nx-service-board-panel', backdropClass: 'cdk-overlay-dark-backdrop' });
  }
  protected showMoves(order: BoardOrder, sheet: TemplateRef<unknown>): void {
    this.selected.set(order);
    this.modalError.set('');
    this.show(sheet, 'Mover ' + order.codigo + ' a otro estado');
  }
  protected chooseMove(order: BoardOrder, target: ServiceStatus, sheet: TemplateRef<unknown>): void {
    if (!this.canMove(order, target) || this.busy()) return;
    this.modal?.close();
    this.selected.set(order);
    this.destination.set(target);
    this.modalError.set('');
    const need = this.needs(order, target);
    this.requirement.set(need);
    this.attempted.set(false);
    if (!need) { void this.move(order, { hacia: target, rowVersion: order.rowVersion }, true); return; }
    this.form = { amount: order.monto ? String(order.monto) : '', detail: '', warranty: this.config().garantiaDiasDefault,
      receiver: order.cliente, document: order.identificacion, payment: '' };
    this.show(sheet, this.actions[need]);
  }
  protected closeModal(): void { this.modal?.close(); }
  protected submit(): void {
    const order = this.selected();
    const target = this.destination();
    if (!order || !target) return;
    this.attempted.set(true);
    const { amount, detail, warranty, receiver, document, payment } = this.form;
    const body: BoardMovement = { hacia: target, rowVersion: order.rowVersion };
    if (this.requirement() === 'presupuesto') {
      const value = Number(amount.replace(',', '.'));
      if (!/^\d+([.,]\d{1,2})?$/.test(amount.trim()) || !Number.isFinite(value) || value < 0 || detail.trim().length < 4) {
        this.modalError.set('Ingresa un monto válido y el detalle del presupuesto.'); return;
      }
      body.presupuesto = { monto: value, detalle: detail };
    } else if (this.requirement() === 'informe') {
      if (detail.trim().length < 4 || !Number.isInteger(warranty) || warranty < 0 || warranty > 3650) {
        this.modalError.set('Completa el trabajo realizado y los días de garantía.'); return;
      }
      body.informe = { trabajoRealizado: detail, garantiaDias: warranty };
    } else {
      if (receiver.trim().length < 2 || !/^\d{10,13}$/.test(document) || order.saldo > 0 && !payment) {
        this.modalError.set('Completa el nombre, la identificación y el pago si hay saldo.'); return;
      }
      body.entrega = { recibeNombre: receiver, recibeCedula: document, formaPago: payment || null };
    }
    void this.move(order, body, false);
  }
  protected async decide(order: BoardOrder, approved: boolean): Promise<void> {
    this.busy.set(true);
    try {
      const updated = await firstValueFrom(this.api.decide(order.id, approved, order.rowVersion));
      this.selected.set(updated);
      this.store(updated);
    } catch (failure) { this.modalError.set(this.failure(failure)); }
    finally { this.busy.set(false); }
  }
  private async move(order: BoardOrder, body: BoardMovement, optimistic: boolean): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    if (optimistic) this.store({ ...order, estado: body.hacia, estadoDesde: new Date().toISOString(), diasEnEstado: 0 });
    try {
      const move = await firstValueFrom(this.api.move(order.id, body));
      this.store(move.orden);
      this.modal?.close();
      this.list.reload();
      clearTimeout(this.notificationTimeout);
      this.notification.set({ move, text: `${order.codigo} pasó a ${this.info[body.hacia].label}` });
      this.notificationTimeout = setTimeout(() => this.notification.set(null), 5000);
    } catch (failure) {
      if (optimistic) { this.store(order); this.error.set(this.failure(failure)); }
      else this.modalError.set(this.failure(failure));
    } finally { this.busy.set(false); }
  }
  protected async undo(): Promise<void> {
    const notice = this.notification();
    if (!notice || this.busy()) return;
    this.busy.set(true);
    try {
      const order = await firstValueFrom(this.api.undo(notice.move.orden.id, notice.move.eventoId));
      this.store(order);
      this.notification.set(null);
      this.list.reload();
    } catch (failure) { this.error.set(this.failure(failure)); }
    finally { this.busy.set(false); }
  }
  protected reload(): void {
    this.overrides.set(new Map());
    this.board.reload();
    this.list.reload();
  }
  private store(order: BoardOrder): void { this.overrides.update(map => new Map(map).set(order.id, order)); }
  private failure(error: unknown): string {
    const problem = (error as { error?: { detail?: string } })?.error;
    return problem?.detail || 'No se pudo actualizar la orden. Intenta nuevamente.';
  }
}
