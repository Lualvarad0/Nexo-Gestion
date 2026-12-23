import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { CalendarApi } from '../../../api/calendar';
import { StockApi } from '../../../api/stock/stock-api';
import { ServiceApi } from '../../../api/service';
import { FieldVisitsApi } from '../../../api/visits/field-visits-api';
import { AuthStore } from '../../../core/auth/auth-store';

export interface RecentItem {
  route: string;
  label: string;
}

@Injectable({ providedIn: 'root' })
export class SidebarData {
  private readonly auth = inject(AuthStore);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly stock = inject(StockApi);
  private readonly services = inject(ServiceApi);
  private readonly visitsApi = inject(FieldVisitsApi);
  private readonly calendar = inject(CalendarApi);
  private readonly changes = signal(0);
  private readonly workspace = computed(() => this.auth.workspace()?.id);
  private readonly timeZone = computed(() => this.auth.workspace()?.timeZone || 'America/Guayaquil');
  readonly today = computed(() => {
    const parts = new Intl.DateTimeFormat('en', {
      year: 'numeric', month: '2-digit', day: '2-digit', timeZone: this.timeZone(),
    }).formatToParts(new Date());
    const value = (type: string) => parts.find((part) => part.type === type)?.value;
    return `${value('year')}-${value('month')}-${value('day')}`;
  });
  readonly dateLabel = computed(() => {
    const parts = new Intl.DateTimeFormat('es-EC', { weekday: 'short', day: 'numeric', month: 'short',
      timeZone: this.timeZone() }).formatToParts(new Date());
    return ['weekday', 'day', 'month'].map(type => parts.find(part => part.type === type)?.value.replaceAll('.', '')).join(' ');
  });

  private readonly orderSummary = rxResource({
    params: () => this.auth.can('Service') && this.workspace() ? { workspace: this.workspace(), revision: this.visitsApi.revision() } : undefined,
    stream: () => this.services.summary(),
  });

  private readonly visits = rxResource({
    params: () => this.workspace() && this.auth.user()?.id ? { day: this.today(), id: this.auth.user()!.id, version: this.visitsApi.revision() } : undefined,
    stream: ({ params }) => this.visitsApi.list(params.day, params.id),
  });

  private readonly calendarItems = rxResource({
    params: () => this.auth.can('Calendar') && this.workspace() ? { workspace: this.workspace(), revision: this.visitsApi.revision() } : undefined,
    stream: () => this.calendar.items({ from: this.today(), to: this.today() }),
  });

  private readonly stockSummary = rxResource({
    params: () => this.auth.can('Inventory') ? this.workspace() : undefined,
    stream: () => this.stock.summary(),
  });

  readonly openOrders = computed(() => this.orderSummary.hasValue() ? this.orderSummary.value().inProcess : undefined);
  readonly lowStock = computed(() => this.stockSummary.hasValue() ? this.stockSummary.value().lowCount : undefined);
  readonly ready = computed(() => this.orderSummary.hasValue() ? this.orderSummary.value().myReady : undefined);
  readonly pickups = computed(() => this.calendarItems.hasValue() ? this.calendarItems.value().filter(
    (item) => item.kind === 'ServiceReady' || item.kind === 'SalePickup',
  ).length : undefined);
  readonly todaysVisits = computed(() => this.visits.hasValue() ? this.visits.value().filter(
    (visit) => visit.fecha === this.today() && visit.estado !== 'Cancelled',
  ) : []);
  readonly pendingVisits = computed(() => this.visits.hasValue() ? this.visits.value().filter(
    (visit) => visit.estado !== 'Cancelled' && visit.estado !== 'Done',
  ).length : undefined);
  readonly nextVisit = computed(() => {
    const now = new Intl.DateTimeFormat('en-GB', {
      hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZone: this.timeZone(),
    }).format(new Date());
    return this.todaysVisits().filter((visit) =>
      visit.estado !== 'Done' && (visit.estado === 'Started' || visit.estado === 'Traveling' || visit.hora.slice(0, 5) >= now),
    ).sort((a, b) => a.hora.localeCompare(b.hora))[0];
  });

  private readonly storageKey = computed(() => {
    const company = this.workspace();
    const user = this.auth.user()?.id;
    return company && user ? `nexo.recent.${company}.${user}` : null;
  });

  readonly recent = computed(() => {
    this.changes();
    const key = this.storageKey();
    if (!this.browser || !key) return [];
    try {
      const entries: unknown = JSON.parse(localStorage.getItem(key) ?? '[]');
      return Array.isArray(entries) ? entries.filter((item): item is RecentItem =>
        typeof item?.label === 'string' && typeof item?.route === 'string' &&
        (/^\/app\/(servicio\/ordenes|clientes\/directorio|clientes-servicio|inventario\/catalogo)\/[^/?#]+$/.test(item.route) || /^\/app\/visitas\?fecha=\d{4}-\d{2}-\d{2}&visita=[a-f0-9-]+$/.test(item.route)),
      ).slice(0, 8) : [];
    } catch {
      return [];
    }
  });

  remember(item: RecentItem): void {
    const key = this.storageKey();
    if (!this.browser || !key || this.recent()[0]?.route === item.route) return;
    try {
      const recent = [item, ...this.recent().filter((entry) => entry.route !== item.route)].slice(0, 8);
      localStorage.setItem(key, JSON.stringify(recent));
      this.changes.update((value) => value + 1);
    } catch {
      // El panel sigue disponible si el navegador bloquea el almacenamiento.
    }
  }
}
