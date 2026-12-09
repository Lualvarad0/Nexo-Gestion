import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import { InventoryAlert } from '../inventory/workshop/inventory-alert';
import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon, LucideGift } from '@lucide/angular';
import { SalesApi } from '../../api/sales';
import { CalendarApi } from '../../api/calendar';
import { ToolsApi } from '../../api/inventory';
import { ServiceApi } from '../../api/service';
import { AuthStore } from '../../core/auth/auth-store';
import { COMPANY_NAV } from '../../core/navigation';
import type { CalendarItem } from '../../interfaces/calendar';
import type { ServiceStatus } from '../../interfaces/service';
import { ICONS } from '../../shared/icons';
import { SERVICE_STATUS, TOOL_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState } from '../../shared/ui';
import { CompleteRows } from '../../shared/ui/complete-rows';
import { SidebarData } from '../../layout/company/sidebar/sidebar-data';

interface Alert {
  id: string;
  title: string;
  detail: string;
  tone: 'err' | 'warn';
  action: string;
  link: string;
  query?: Record<string, boolean>;
}

const DAY = 86_400_000;
const days = (count: number) => `${count} ${count === 1 ? 'día' : 'días'}`;

function waitingDays(item: CalendarItem, today: Date): number {
  const match = /desde (\d{2})\/(\d{2})/.exec(item.title);
  if (!match) return 0;
  const since = new Date(today.getFullYear(), Number(match[2]) - 1, Number(match[1]));
  if (since > today) since.setFullYear(since.getFullYear() - 1);
  return Math.max(0, Math.floor((today.getTime() - since.getTime()) / DAY));
}

@Component({
  selector: 'nx-home-page',
  imports: [EmptyState, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe, NgTemplateOutlet, Modal, CompleteRows, InventoryAlert],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-page.html',
  styleUrl: './home-page.css',
})
export class HomePage {
  protected readonly auth = inject(AuthStore);
  private readonly sidebar = inject(SidebarData);
  private readonly toolsApi = inject(ToolsApi);
  private readonly serviceApi = inject(ServiceApi);
  private readonly calendarApi = inject(CalendarApi);
  private readonly salesApi = inject(SalesApi);
  protected readonly salesHome = computed(() => this.auth.workspace()?.role === 'Sales');
  protected readonly sales = rxResource({
    params: () => this.salesHome() && this.auth.can('Sales') ? this.auth.user()?.id : undefined,
    stream: ({ params }) => this.salesApi.summary({ sellerId: params }),
  });
  private readonly workspace = computed(() => this.auth.workspace()?.id);
  private readonly zone = computed(() => this.auth.workspace()?.timeZone || 'America/Guayaquil');
  private readonly now = new Date();
  private readonly today = this.sidebar.today;
  protected readonly icons = ICONS;
  protected readonly gift = LucideGift.icon;
  protected readonly serviceStatus = SERVICE_STATUS;
  protected readonly toolStatus = TOOL_STATUS;
  protected readonly orderTone: Record<ServiceStatus, string> = {
    Received: 'blue', Diagnosing: 'blue', PendingApproval: 'amber', Repairing: 'violet',
    ReadyForDelivery: 'green', Delivered: 'green',
  };
  protected readonly alertsOpen = signal(false);
  protected readonly agendaView = signal<'list' | 'calendar'>('list');
  protected readonly weekdays = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];
  protected readonly firstDayColumn = computed(() => ((new Date(this.today()).getUTCDay() + 6) % 7) + 1);

  private dateAfter(count: number): string {
    return new Date(Date.parse(this.today()) + count * DAY).toISOString().slice(0, 10);
  }

  private readonly service = rxResource({
    params: () => !this.salesHome() && this.auth.can('Service') ? this.workspace() : undefined,
    stream: () => this.serviceApi.summary(),
  });
  private readonly tools = rxResource({
    params: () => !this.salesHome() && this.auth.can('Tools') ? this.workspace() : undefined,
    stream: () => this.toolsApi.list({ mine: true }),
  });
  private readonly calendar = rxResource({
    params: () => this.auth.can('Calendar') ? this.workspace() : undefined,
    stream: () => this.calendarApi.items({ from: this.today(), to: this.dateAfter(14) }),
  });

  protected readonly greeting = computed(() => {
    const hour = Number(new Intl.DateTimeFormat('en', { hour: 'numeric', hourCycle: 'h23', timeZone: this.zone() }).format(this.now));
    const salutation = hour < 12 ? 'Buenos días' : hour < 19 ? 'Buenas tardes' : 'Buenas noches';
    const first = this.auth.user()?.fullName.trim().split(/\s+/)[0];
    return first ? `${salutation}, ${first}` : salutation;
  });
  protected readonly subtitle = computed(() => {
    const month = new Intl.DateTimeFormat('es-EC', { month: 'long', year: 'numeric', timeZone: this.zone() }).format(this.now);
    return `${this.auth.workspace()?.name ?? ''} · ${month.charAt(0).toUpperCase()}${month.slice(1)}`;
  });

  protected readonly myTools = computed(() => this.tools.hasValue() ? this.tools.value() : []);
  protected readonly myOrders = computed(() => this.service.hasValue() ? this.service.value().myOrders : []);
  private readonly items = computed(() => this.calendar.hasValue() ? this.calendar.value() : []);
  private readonly me = computed(() => this.auth.user()?.id);
  protected readonly birthday = computed(() => this.items().find((item) =>
    item.kind === 'Birthday' && item.refId === this.me() && item.date <= this.dateAfter(7),
  ));
  private readonly pickups = computed(() => this.items()
    .filter((item) => (item.kind === 'ServiceReady' || item.kind === 'SalePickup') && item.date === this.today())
    .map((item) => ({ item, days: waitingDays(item, this.now) }))
    .sort((a, b) => b.days - a.days));
  private readonly approvals = computed(() => this.myOrders().filter((order) => order.status === 'PendingApproval'));

  protected readonly agenda = computed(() => this.items().filter((item) =>
    item.kind !== 'ServiceReady' && item.kind !== 'SalePickup' &&
    (item.informative || item.responsibleId === this.me() || item.participants.some((person) => person.id === this.me()) ||
      item.kind === 'NationalHoliday'),
  ));
  protected readonly agendaDay = linkedSignal(() => this.agenda()[0]?.date ?? this.today());
  protected readonly agendaRows = computed(() => this.agendaView() === 'calendar'
    ? this.agenda().filter((item) => item.date === this.agendaDay()) : this.agenda());
  protected readonly agendaDays = computed(() => Array.from({ length: 15 }, (_, index) => {
    const date = this.dateAfter(index);
    return { date, isToday: index === 0, count: this.agenda().filter((event) => event.date === date).length };
  }));

  protected readonly alerts = computed<Alert[]>(() => [
    ...this.pickups().map(({ item, days: waiting }): Alert => ({
      id: item.id,
      title: `${item.kind === 'ServiceReady' ? 'Equipo sin retirar' : 'Venta sin retirar'} · ${item.customer ?? 'Cliente'}`,
      detail: `${days(waiting)}${item.code ? ' · ' + item.code : ''}`,
      tone: 'err', action: 'Avisar',
      link: item.kind === 'ServiceReady' && item.refId ? `/app/servicio/ordenes/${item.refId}` : '/app/ventas/entregas',
      query: item.kind === 'ServiceReady' && this.auth.can('Service', 'Edit') ? { recordar: true } : undefined,
    })),
    ...this.approvals().map((item): Alert => ({
      id: item.id, title: `Presupuesto sin respuesta · ${item.customerName}`,
      detail: `${item.code} · ${item.brand} ${item.model}`.trim(), tone: 'warn', action: 'Recordar',
      link: `/app/servicio/ordenes/${item.id}`,
      query: this.auth.can('Service', 'Edit') ? { presupuesto: true } : undefined,
    })),
  ]);

  protected readonly kpis = computed(() => {
    const service = this.service.hasValue() ? this.service.value() : null;
    const pickups = this.pickups();
    const approvals = this.approvals();
    const next = this.sidebar.nextVisit();
    const rows = [
      { tone: 'blue', label: 'Por reparar o entregar', value: service?.myOpen ?? 0, icon: ICONS.wrench,
        hint: service ? `${service.myReady} ${service.myReady === 1 ? 'listo' : 'listos'} · ${service.inProcess} en proceso en la empresa` : '',
        link: '/app/servicio/ordenes', show: this.auth.can('Service') },
      { tone: 'amber', label: 'Retiros pendientes', value: pickups.length, icon: ICONS.clock,
        hint: pickups.length ? `El más antiguo lleva ${days(pickups[0].days)}` : 'Ninguno pendiente',
        link: this.auth.can('Service') ? '/app/servicio/listos' : '/app/calendario', show: this.auth.can('Calendar') },
      { tone: 'violet', label: 'Esperando aprobación', value: approvals.length, icon: ICONS.clipboard,
        hint: approvals[0]?.customerName ?? 'Sin presupuestos pendientes',
        link: '/app/servicio/en-proceso', show: this.auth.can('Service') },
      { tone: 'green', label: 'Visitas de hoy', value: this.sidebar.todaysVisits().length, icon: ICONS.pin,
        hint: next ? `Próxima a las ${next.hora.slice(0, 5)}` : 'Sin visitas próximas',
        link: '/app/visitas',
        show: this.auth.can('Visits') || this.auth.can('Service') },
    ];
    return rows.filter((row) => row.show);
  });

  protected readonly modules = computed(() => COMPANY_NAV.filter((module) =>
    module.path !== 'inicio' && (!module.role || module.role === this.auth.workspace()?.role) &&
    module.modules.some((permission) => this.auth.can(permission)) &&
    !(module.hideIfCan && this.auth.can(module.hideIfCan)),
  ));

  protected isToday(item: CalendarItem): boolean { return item.date === this.today(); }

  protected eventTone(item: CalendarItem): string {
    if (item.kind === 'Visit') return 'green';
    if (item.kind === 'Birthday' || item.kind === 'CompanyAnniversary' || item.kind === 'NationalHoliday') return 'red';
    if (item.kind === 'ExpectedReception' || item.kind === 'Reception') return 'blue';
    return 'violet';
  }

  protected area(item: CalendarItem): string { return item.type || item.area; }
}
