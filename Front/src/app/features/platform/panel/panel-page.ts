import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  LucideBuildingComplex, LucideCircleDollarSign, LucideClock, LucideDynamicIcon, LucideGauge, LucideHourglass, LucideLayoutPanelTop, LucideLifeBuoy, LucideMailX, LucidePause,
  LucideServerCrash, LucideTriangleAlert, LucideUsers, LucideWrench,
} from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { PlatformApi, type PlatformAttention } from '../../../api/platform';
import { AuthStore } from '../../../core/auth/auth-store';
import { Board, BoardBlockTemplate, BoardState } from '../../../shared/board';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { DatePopover, formatDate, isIso, limitsOf, todayInEcuador } from '../../../shared/date';
import { Toaster } from '../../../shared/toaster';
import { homeGreeting } from '../../home/home-greeting';
import { iconOf, lookOf, plural, when } from '../audit/audit-data';
import { HealthFeed } from '../health-feed';
import { PlatformRelativeDate } from '../platform-relative-date';
import { ActivationFunnel } from './activation-funnel';
import { IncomeChart } from './income-chart';
import { PanelApi, money, monthName, number, type PanelData, type PanelKpi, type PanelRange } from './panel-data';
import { RankingBars } from './ranking-bars';
import { Sparkline } from './sparkline';
import { UsageHeatmap } from './usage-heatmap';

const SHOWN = 4;
const RANGE_TEXT = { hoy: 'hoy', '7d': '7 días', '30d': '30 días', '12m': '12 meses' };
const LONG_DATE = new Intl.DateTimeFormat('es-EC', { weekday: 'long', day: 'numeric', month: 'long', timeZone: 'America/Guayaquil' });

/** Panel del superadministrador: bloques que cada quien ordena, ensancha u oculta. */
@Component({
  selector: 'nx-platform-dashboard',
  imports: [ActivationFunnel, Board, BoardBlockTemplate, IncomeChart, LucideDynamicIcon, PlatformRelativeDate, RankingBars, RouterLink, Sparkline, UsageHeatmap],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './panel-page.css',
  templateUrl: './panel-page.html',
})
export class PlatformDashboardPage {
  private readonly api = inject(PanelApi);
  private readonly platform = inject(PlatformApi);
  private readonly auth = inject(AuthStore);
  private readonly dialogs = inject(ConfirmDialogService);
  private readonly toaster = inject(Toaster);
  private readonly dates = inject(DatePopover);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly query = toSignal(this.route.queryParamMap);
  private readonly health = toSignal(inject(HealthFeed).stream);

  protected readonly icons = {
    customize: LucideLayoutPanelTop.icon, warning: LucideTriangleAlert.icon, companies: LucideBuildingComplex.icon, income: LucideCircleDollarSign.icon,
    users: LucideUsers.icon, orders: LucideWrench.icon, support: LucideLifeBuoy.icon,
  };
  private readonly attentionIcons: Record<PlatformAttention['type'], typeof LucideMailX.icon> = {
    support: LucideClock.icon, invitations: LucideMailX.icon, capacity: LucideGauge.icon, 'plan-ending': LucideHourglass.icon, suspended: LucidePause.icon, 'server-error': LucideServerCrash.icon,
  };

  /** Disposición por defecto: el orden de esta lista. */
  protected readonly board = new BoardState('plataforma', {
    kpi: { title: 'Indicadores', width: 12, widths: [12], bare: true },
    att: { title: 'Requiere tu atención', width: 8, widths: [4, 6, 8, 12] }, sys: { title: 'Estado del sistema', width: 4, widths: [4, 6] },
    mrr: { title: 'Ingresos recurrentes por mes', width: 8, widths: [6, 8, 12] }, plan: { title: 'Empresas por plan', width: 4, widths: [4, 6] },
    act: { title: 'Empresas más activas', width: 6, widths: [4, 6, 8] }, heat: { title: 'Cuándo se usa Nexo', width: 6, widths: [6, 8, 12] },
    fun: { title: 'Activación de empresas nuevas', width: 4, widths: [4, 6, 8, 12] }, sop: { title: 'Soporte', width: 4, widths: [4, 6] },
    aud: { title: 'Actividad reciente', width: 4, widths: [4, 6] },
  });

  protected readonly ranges = [{ key: 'hoy', label: 'Hoy' }, { key: '7d', label: '7 días' }, { key: '30d', label: '30 días' }, { key: '12m', label: '12 meses' }] as const;
  protected readonly range = computed<PanelRange>(() => {
    const query = this.query();
    const [key, from, to] = [query?.get('rango'), query?.get('desde'), query?.get('hasta')];
    if (key === 'personalizado' && isIso(from) && isIso(to)) return { key, from, to };
    return this.ranges.some((r) => r.key === key) ? { key } as PanelRange : { key: '7d' };
  }, { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) });
  protected readonly source = rxResource({ params: () => this.range(), stream: ({ params }) => this.api.load(params) });
  /** Al cambiar de rango o refrescar se sigue viendo lo anterior hasta que llega lo nuevo. */
  protected readonly data = linkedSignal<PanelData | undefined, PanelData | undefined>({
    source: () => (this.source.hasValue() ? this.source.value() : undefined), computation: (value, previous) => value ?? previous?.value,
  });

  protected readonly greeting = computed(() => homeGreeting(new Date(this.data()?.panel.now ?? Date.now()), 'America/Guayaquil', this.auth.user()?.fullName));
  protected readonly today = computed(() => { const text = LONG_DATE.format(new Date(this.data()?.panel.now ?? Date.now())).replace(',', ''); return text[0].toUpperCase() + text.slice(1); });
  protected readonly rangeText = computed(() => {
    const r = this.range();
    if (r.key !== 'personalizado') return RANGE_TEXT[r.key];
    return r.from === r.to ? formatDate(r.from) : `${formatDate(r.from)} – ${formatDate(r.to)}`;
  });

  protected readonly kpis = computed(() => {
    const p = this.data()?.panel;
    if (!p) return [];
    const { kpis: k, totals: t } = p;
    const range = this.rangeText();
    const previousMonth = p.income.at(-2);
    return [
      { icon: this.icons.companies, label: 'Empresas activas', value: number(k.companies.value), delta: this.difference(k.companies), series: k.companies.series, link: '/plataforma/empresas', params: { estado: 'Active' },
        hint: `de ${t.companies} · ${t.companiesInUse} ${t.companiesInUse === 1 ? 'usó' : 'usaron'} Nexo · ${range}` },
      { icon: this.icons.income, label: 'Ingreso mensual', value: k.income ? money(k.income.value) : '—', delta: k.income && this.percent(k.income), series: k.income?.series ?? [], link: '/plataforma/planes', params: {},
        hint: previousMonth ? `estimado · ${monthName(previousMonth.month)}: ${money(previousMonth.amount)}` : 'falta configurar la tarifa de los planes' },
      { icon: this.icons.users, label: 'Usuarios activos', value: number(k.users.value), delta: this.difference(k.users), series: k.users.series, link: '/plataforma/usuarios', params: {},
        hint: `de ${plural(t.registeredUsers, 'registrado', 'registrados')} · ${range}` },
      { icon: this.icons.orders, label: 'Órdenes creadas', value: number(k.orders.value), delta: this.percent(k.orders), series: k.orders.series, link: '/plataforma/empresas', params: {}, hint: `en todas las empresas · ${range}` },
      { icon: this.icons.support, label: 'Soporte abierto', value: number(k.support.value), delta: t.staleTickets ? { text: `${t.staleTickets} > 24 h`, tone: 'dn', mark: '▼' } : null, series: k.support.series, link: '/admin/soporte', params: {},
        hint: t.responseHours === null ? `sin respuestas que medir · ${range}` : `primera respuesta en ${t.responseHours < 1 ? 'menos de 1 h' : number(Math.round(t.responseHours)) + ' h'}` },
    ];
  });

  protected readonly plans = computed(() => {
    const plans = this.data()?.panel.plans ?? [];
    const total = plans.reduce((sum, p) => sum + p.companies, 0);
    return { total, rows: plans.map((p) => ({ ...p, share: total ? (p.companies / total) * 100 : 0 })), label: plans.map((p) => `${p.companies} ${p.name}`).join(', ') };
  });
  protected readonly income = computed(() => {
    const months = this.data()?.panel.income ?? [];
    if (!months.length) return null;
    return { months, now: months[months.length - 1], change: months[months.length - 1].amount - months[months.length - 2].amount };
  });

  protected readonly allAttention = signal(false);
  protected readonly attention = computed(() => {
    const items = this.data()?.attention ?? [];
    return { items: (this.allAttention() ? items : items.slice(0, SHOWN)).map((i) => ({ ...i, icon: this.attentionIcons[i.type], link: this.attentionLink(i) })), more: items.length - SHOWN };
  });

  /** Mientras no llega la consulta en vivo del menú, se usa la última muestra que trae el panel. */
  protected readonly system = computed(() => {
    const live = this.health();
    if (live) {
      const count = (state: string) => live.services.filter((s) => s.state === state).length;
      const issues = live.services.filter((s) => s.state !== 'Operativo').sort((a, b) => Number(b.state === 'Caído') - Number(a.state === 'Caído'))
        .map((s) => { const check = s.checks.find((c) => c.state === s.state); return { id: s.id, name: s.name, down: s.state === 'Caído', detail: check ? `${check.label}: ${check.value}` : s.state }; });
      return { known: true, working: count('Operativo'), warning: count('Aviso'), down: count('Caído'), issues };
    }
    const sample = this.data()?.system;
    return { known: !!sample?.sampledAt, working: sample?.working ?? 0, warning: sample?.warning ?? 0, down: sample?.down ?? 0,
      issues: (sample?.issues ?? []).map((s) => ({ id: s.id, name: s.name, down: s.state === 'Caído', detail: s.state === 'Caído' ? 'No responde' : 'Con aviso' })) };
  });
  protected readonly systemNotices = computed(() => this.system().warning + this.system().down);

  protected readonly money = money;
  protected readonly when = when;
  protected readonly iconOf = iconOf;
  protected readonly toneOf = (category: string) => lookOf(category).tone;

  constructor() {
    const refresh = setInterval(() => { if (!document.hidden && !this.board.editing()) this.source.reload(); }, 60_000);
    inject(DestroyRef).onDestroy(() => clearInterval(refresh));
  }

  /** El periodo queda en la dirección: se puede recargar, compartir o volver atrás. */
  protected setRange(range: PanelRange): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { rango: range.key, ...(range.key === 'personalizado' ? { desde: range.from, hasta: range.to } : {}) } });
  }

  protected pickRange(origin: HTMLElement): void {
    const now = todayInEcuador();
    const shown = this.data()?.panel.range;
    this.dates.open({
      origin, range: true, today: now, limits: limitsOf('reporte', now), value: shown ? { from: shown.from, to: shown.to } : null,
      done: (value) => { if (value) this.setRange({ key: 'personalizado', ...value }); },
    });
  }

  private difference(k: PanelKpi) {
    const change = k.value - (k.previous ?? k.value);
    return change ? { text: `${change > 0 ? '+' : '−'}${number(Math.abs(change))}`, tone: change > 0 ? 'up' : 'dn', mark: change > 0 ? '▲' : '▼' } : null;
  }

  /** Sin un periodo anterior con datos no hay porcentaje que calcular. */
  private percent(k: PanelKpi) {
    if (!k.previous) return this.difference({ ...k, previous: null });
    const change = Math.round(((k.value - k.previous) / k.previous) * 100);
    return change ? { text: `${change > 0 ? '+' : '−'}${number(Math.abs(change))} %`, tone: change > 0 ? 'up' : 'dn', mark: change > 0 ? '▲' : '▼' } : null;
  }

  private attentionLink(item: PlatformAttention): string[] | null {
    if (item.type === 'invitations') return null;
    if (item.type === 'server-error' || !item.targetId) return ['/plataforma/estado'];
    if (item.type === 'plan-ending' || item.type === 'capacity') return ['/plataforma/empresas', item.targetId, 'plan'];
    return item.type === 'support' ? ['/admin/soporte', item.targetId] : ['/plataforma/empresas', item.targetId];
  }

  protected async resendExpired(): Promise<void> {
    try {
      const companies = (await firstValueFrom(this.platform.dashboard())).expiredInvitations;
      if (!companies.length) { this.source.reload(); return; }
      const choice = await this.dialogs.confirm({
        title: `Reenviar ${plural(companies.length, 'invitación vencida', 'invitaciones vencidas')}`,
        message: `Se enviará una nueva invitación de propietario a: ${companies.map((c) => c.name).join(', ')}.`,
        tone: 'warning', confirmText: 'Reenviar', cancelText: 'Cancelar',
      });
      if (choice !== 'confirm') return;
      await Promise.all(companies.map((c) => firstValueFrom(this.platform.sendInvitation(c.id, { fullName: c.ownerName, email: c.ownerEmail, role: 'CompanyOwner', message: null }))));
      this.toaster.show(`${companies.length === 1 ? 'Se reenvió' : 'Se reenviaron'} ${plural(companies.length, 'invitación', 'invitaciones')}.`);
    } catch {
      this.toaster.show('No se pudieron reenviar todas las invitaciones. Revisa la bandeja.', 'err');
    }
    this.source.reload();
  }
}
