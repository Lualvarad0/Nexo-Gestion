import { ResponsiveTable } from '../../shared/responsive';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { map, timer } from 'rxjs';
import { LucideChartColumn, LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { LoadError, Loading, PageHeader } from '../../shared/ui';
import { PlatformApi } from '../../api/platform';
import { PlatformStatusStrip } from './platform-status-strip';
import { SupportLive } from '../support/support-live';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { Toaster } from '../../shared/ui';
import { firstValueFrom } from 'rxjs';
import { SupportApi, STATUS_LABELS, STATUS_TONES, TicketStatus } from '../support/support-api';
import { AUDIT_CATEGORY, COMPANY_STATUS, PLAN_LABEL } from '../../shared/labels';
import { translatePlatformRoles } from '../../shared/platform-role-labels';

const MONTHS = ['Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic'];

@Component({
  selector: 'nx-platform-dashboard',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, RouterLink, LucideDynamicIcon, PlatformStatusStrip],
  styleUrls: ['./platform.css', './platform-panels.css', './platform-chart.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Panel de plataforma" [subtitle]="pageSummary()" [icon]="icons.grid">
      <div class="pt-period" role="group" aria-label="Periodo del panel">
        @for (option of periods; track option.value) {
          <button type="button" [attr.aria-pressed]="period() === option.value" [class.active]="period() === option.value" (click)="setPeriod(option.value)">{{ option.label }}</button>
        }
      </div>
    </nx-page-header>
    <nx-platform-status-strip />

    @if (data.isLoading()) {
      <nx-loading />
    } @else if (data.error()) {
      <nx-load-error message="No pudimos cargar el panel.">
        <button class="btn btn-sm btn-secondary" (click)="data.reload()">Reintentar</button>
      </nx-load-error>
    } @else if (data.value(); as d) {
      @if (summary.value(); as s) {
        <div class="pt-kpis pt-kpis-five">
          <a class="pt-kpi" data-tone="green" routerLink="/plataforma/empresas" [queryParams]="{ estado: 'Active' }">
            <span class="lbl"><span class="pt-ico ok"><svg [lucideIcon]="icons.ok" aria-hidden="true"></svg></span>Empresas activas</span>
            <div class="val">{{ s.activeCompanies }}</div><span class="hint">+{{ s.newCompaniesThisMonth }} este mes · {{ s.companiesUsedThisWeek }} con uso esta semana</span>
          </a>
          <a class="pt-kpi" data-tone="amber" routerLink="/plataforma/empresas" [queryParams]="{ estado: 'Pending' }">
            <span class="lbl"><span class="pt-ico warn"><svg [lucideIcon]="icons.clock" aria-hidden="true"></svg></span>Por activar</span>
            <div class="val">{{ s.pendingCompanies }}</div><span class="hint">{{ s.expiredInvitations }} con invitación vencida</span>
          </a>
          <a class="pt-kpi" data-tone="red" routerLink="/plataforma/soporte">
            <span class="lbl"><span class="pt-ico err"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg></span>Soporte abierto</span>
            <div class="val">{{ s.openTickets }}</div><span class="hint">{{ s.ticketsWithoutResponse24Hours }} sin respuesta hace más de 24 h</span>
          </a>
          <a class="pt-kpi" data-tone="violet" routerLink="/plataforma/usuarios" [queryParams]="{ periodo: period() }">
            <span class="lbl"><span class="pt-ico"><svg [lucideIcon]="icons.users" aria-hidden="true"></svg></span>Usuarios activos</span>
            <div class="val">{{ s.activeUsers }}</div><span class="hint">de {{ s.registeredUsers }} registrados</span>
          </a>
          <a class="pt-kpi" data-tone="blue" routerLink="/plataforma/empresas" [queryParams]="{ periodo: period(), actividad: 'ordenes' }">
            <span class="lbl"><span class="pt-ico info"><svg [lucideIcon]="icons.wrench" aria-hidden="true"></svg></span>Órdenes creadas</span>
            <div class="val">{{ s.ordersCreated }}</div><span class="hint">En todas las empresas · {{ period() === '1d' ? 'hoy' : period() === '7d' ? '7 días' : '30 días' }}</span>
          </a>
        </div>
      }      <div class="platform-attention-support-grid"><section class="pt-panel platform-attention-card">
          <header class="card-hd"><span class="pt-ico warn"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg></span><h3>Requiere tu atención</h3></header>
          <div class="card-bd">
            @if (attention.isLoading()) { <p class="muted">Revisando pendientes…</p> }
            @else if (attention.error()) { <p class="text-err">No se pudieron cargar los pendientes.</p> }
            @else {
              @for (item of attention.value() ?? []; track item.type + item.title) {
                <article class="platform-attention">
                  <span class="pt-ico" [class.err]="item.severity === 'high'" [class.warn]="item.severity === 'medium'"><svg [lucideIcon]="attentionIcon(item.type)" aria-hidden="true"></svg></span>
                  <div><strong>{{ item.title }}</strong><small>{{ item.detail }}</small></div>
                  @if (item.type === 'invitations') { <button class="btn btn-sm btn-secondary" type="button" (click)="resendExpired()">{{ item.action }}</button> }
                  @else if (item.targetId) { <a class="btn btn-sm btn-secondary" [routerLink]="attentionRoute(item)">{{ item.action }}</a> }
                  @else { <a class="btn btn-sm btn-secondary" routerLink="/plataforma/estado">{{ item.action }}</a> }
                </article>
              } @empty { <div class="platform-attention-empty"><span aria-hidden="true">✓</span><strong>Todo en orden ✓</strong></div> }
            }
          </div>
        </section><section class="pt-panel platform-support-card">
        <header class="card-hd"><span class="pt-ico info"><svg [lucideIcon]="icons.mail" aria-hidden="true"></svg></span><h3>Soporte</h3><span class="end small muted">{{ support.summary.value()?.pendientes ?? 0 }} abiertos · {{ support.summary.value()?.resueltosMes ?? 0 }} resueltos este mes</span></header>
        <div class="card-bd">
          @if (supportTickets.isLoading()) { <p class="muted">Cargando conversaciones…</p> }
          @else if (supportTickets.error()) { <p class="text-err">No se pudieron cargar los tickets.</p> }
          @else {
            @for (ticket of supportTickets.value()?.items?.slice(0, 4) ?? []; track ticket.id) {
              <a class="platform-ticket" [routerLink]="['/admin/soporte', ticket.id]">
                <span class="platform-ticket-logo">{{ companyInitials(ticket.empresa ?? 'Nexo') }}</span>
                <span class="platform-ticket-copy"><strong>{{ ticket.asunto }}</strong><small>{{ ticket.empresa ?? 'Empresa' }} · {{ ticket.ultimoAutor || 'Soporte Nexo' }}: {{ ticket.ultimoMensaje || ticket.codigo }}</small></span>
                <span class="platform-ticket-meta"><time>{{ relativeTime(ticket.actualizadoEn) }}</time><span class="command-badge" [attr.data-tone]="ticketTone(ticket.estado)">{{ ticketLabel(ticket.estado) }}</span></span>
                @if (ticket.noLeido) { <span class="platform-ticket-unread" aria-label="No leído"></span> }
              </a>
            } @empty { <p class="muted">No hay conversaciones de soporte.</p> }
          }
          <a class="btn btn-sm btn-ghost mt-2" routerLink="/admin/soporte">Abrir bandeja</a>
        </div>
      </section></div><div class="platform-company-panel"><section class="pt-panel">
          <header class="card-hd"><span class="pt-ico"><svg [lucideIcon]="icons.building" aria-hidden="true"></svg></span><h3>Empresas</h3></header>
          <div class="card-bd">
            <form class="platform-company-search" (submit)="$event.preventDefault()">
              <label class="field"><span>Buscar empresa</span><input #companySearch class="input" type="search" placeholder="Nombre, identificador o correo" (input)="query.set(companySearch.value)" /></label>
              <a class="btn btn-secondary" routerLink="/plataforma/empresas" [queryParams]="{ buscar: query().trim() || null }">Abrir directorio</a>
            </form>
            @if (companyMatches().length) {
              <div class="platform-company-table-scroll">
                <table nxResponsiveTable="Empresas" class="platform-company-table">
                  <thead><tr><th data-rt="titulo" data-rt-icon="building">Empresa</th><th data-rt="secundario">Plan</th><th data-rt="dato" data-rt-icon="user">Usuarios</th><th data-rt="dato">Uso del plan</th><th data-rt="dato">Última actividad</th><th data-rt="estado">Estado</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
                  <tbody>
                    @for (company of companyMatches(); track company.id) {
                      <tr>
                        <td><span class="platform-company-name"><i>{{ companyInitials(company.name) }}</i><span><b>{{ company.name }}</b><small>{{ company.city || 'Ecuador' }} · {{ company.slug }}</small></span></span></td>
                        <td>{{ planLabel[company.plan] }}</td>
                        <td>{{ company.users }}<small class="platform-cell-sub">{{ company.pendingInvitations }} invitaciones</small></td>
                        <td>@if (company.userLimit) { <span class="platform-usage"><i [class.warn]="usage(company) >= 85" [style.width.%]="usage(company)"></i></span><small class="platform-cell-sub">{{ company.users + company.pendingInvitations }} / {{ company.userLimit }}</small> } @else { <small>Sin límite</small> }</td>
                        <td>{{ relativeTime(company.lastActivity || company.createdAt) }}</td>
                        <td><span class="platform-company-status" [attr.data-status]="company.status">{{ companyStatus[company.status].label }}</span></td>
                        <td><a class="btn btn-sm btn-secondary" [routerLink]="['/plataforma/empresas', company.id]">{{ company.status === 'Active' ? 'Entrar como soporte' : company.status === 'Suspended' ? 'Reactivar' : 'Revisar' }}</a></td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
              <a class="platform-view-all" routerLink="/plataforma/empresas">Ver las {{ companies.value()?.length ?? 0 }} empresas →</a>
            } @else {
              @if (companies.isLoading()) { <p class="muted">Cargando empresas…</p> }
              @else if (companies.error()) { <p class="text-err">No se pudo cargar el directorio.</p> }
              @else { <p class="muted">No se encontraron empresas.</p> }
            }
          </div>
        </section></div><div class="platform-overview-grid">
        <section class="pt-panel">
          <div class="card-hd"><span class="pt-ico audit-tone"><svg [lucideIcon]="chart" aria-hidden="true"></svg></span><h3>Espacios creados por mes</h3><span class="end platform-chart-legend"><span><i class="real"></i>Reales</span><span><i class="test"></i>Prueba</span></span></div>
          <div class="card-bd">
            <div class="platform-month-chart" role="list" aria-label="Espacios creados en los últimos seis meses">
              @for (m of d.createdPerMonth; track m.year * 100 + m.month) {
                <div class="platform-month-cell" role="listitem" [attr.aria-label]="monthName(m.month) + ' ' + m.year + ': ' + m.count + ' espacios, ' + m.realCount + ' reales y ' + m.testCount + ' de prueba'">
                  <b class="platform-month-total">{{ m.count }}@if (m.testCount > 0) { <small>({{ m.realCount }} reales)</small> }</b>
                  <div class="platform-month-stack" aria-hidden="true">
                    @if (m.realCount > 0) { <i class="real" [style.height.%]="(m.realCount / maxMonth()) * 100"></i> }
                    @if (m.testCount > 0) { <i class="test" [style.height.%]="(m.testCount / maxMonth()) * 100"></i> }
                  </div>
                  <span class="platform-month-label">{{ monthName(m.month) }} {{ m.year % 100 }}</span>
                </div>
              }
            </div>
            @if (testSpacesOutnumberReal()) {
              <p class="platform-chart-note" role="note">En los últimos seis meses se crearon más espacios de prueba que reales. Los espacios E2E se eliminan automáticamente después de 24 horas.</p>
            }
          </div>
        </section>
        <section class="pt-panel">
          <div class="card-hd"><span class="pt-ico"><svg [lucideIcon]="icons.history" aria-hidden="true"></svg></span><h3>Auditoría</h3><span class="end"><a class="btn btn-sm btn-ghost" routerLink="/plataforma/historial">Ver todo</a></span></div>
          <div class="card-bd">
            <ul class="platform-audit-list">
              @for (a of d.recentActions; track a.id) {
                <li class="platform-audit-row">
                  <span class="pt-ico audit-tone"><svg [lucideIcon]="auditLook[a.category].icon" aria-hidden="true"></svg></span>
                  <div class="platform-audit-copy"><strong>{{ translateRoles(a.description) }}</strong><small>{{ a.userName }} · {{ a.companyName ?? a.companySlug ?? 'Plataforma' }}</small></div>
                  <time>{{ relativeAuditTime(a.at) }}</time>
                </li>
              } @empty {
                <li><div class="muted">Aún no hay acciones registradas.</div></li>
              }
            </ul>
          </div>
        </section>
      </div>
    }
  `,
})
export class PlatformDashboardPage {
  private readonly api = inject(PlatformApi);
  private readonly supportApi = inject(SupportApi);
  protected readonly support = inject(SupportLive);
  protected readonly supportTickets = rxResource({ stream: () => this.supportApi.list(true, { pagina: 1, recientes: true }) });
  private readonly dialogs = inject(ConfirmDialogService);
  private readonly toaster = inject(Toaster);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly queryParams = toSignal(this.route.queryParamMap);
  private readonly now = toSignal(timer(0, 60_000).pipe(map(() => new Date())), { initialValue: new Date() });
  protected readonly icons = ICONS;
  protected readonly periods = [{ value: '1d', label: 'Hoy' }, { value: '7d', label: '7 días' }, { value: '30d', label: '30 días' }] as const;
  protected readonly period = computed(() => {
    const value = this.queryParams()?.get('periodo');
    return value === '1d' || value === '30d' ? value : '7d';
  });
  protected readonly pageSummary = computed(() => {
    const date = new Intl.DateTimeFormat('es-EC', { dateStyle: 'full', timeStyle: 'short', timeZone: 'America/Guayaquil' }).format(this.now());
    const services = this.systemStatus.value() ?? [];
    const degraded = services.filter(service => service.status !== 'ok').length;
    const state = this.systemStatus.isLoading() ? 'consultando el estado del sistema' : degraded === 0
      ? 'todo funcionando' : `${degraded} ${degraded === 1 ? 'servicio con demora' : 'servicios con demora'}`;
    return `${date} · ${state}`;
  });
  protected readonly chart = LucideChartColumn.icon;
  protected readonly planLabel = PLAN_LABEL;
  protected readonly companyStatus = COMPANY_STATUS;
  protected readonly auditLook = AUDIT_CATEGORY;
  protected readonly data = rxResource({ stream: () => this.api.dashboard() });
  protected readonly attention = rxResource({ stream: () => this.api.attention() });
  protected readonly summary = rxResource({ stream: () => this.api.summary(this.period()) });
  protected readonly systemStatus = rxResource({ stream: () => this.api.systemStatus() });
  protected readonly companies = rxResource({ stream: () => this.api.companies() });
  protected readonly query = signal('');
  protected readonly unclassified = computed(() => (this.companies.value() ?? []).filter(company => company.status !== 'Archived' && !company.activity).length);
  protected readonly companyMatches = computed(() => {
    const query = this.query().trim().toLocaleLowerCase('es');
    return (this.companies.value() ?? []).filter(c =>
      c.status !== 'Archived' && !this.isTestCompany(c) && [c.name, c.slug, c.ownerEmail].some(value => value.toLocaleLowerCase('es').includes(query)))
      .sort((a, b) => Date.parse(b.lastActivity ?? b.createdAt) - Date.parse(a.lastActivity ?? a.createdAt)).slice(0, 5);
  });
  protected readonly lowCapacity = computed(() => (this.companies.value() ?? [])
    .filter(company => company.status === 'Active' && company.userLimit != null)
    .map(company => ({ company, remaining: Math.max(0, (company.userLimit ?? 0) - company.users - company.pendingInvitations) }))
    .filter(item => item.remaining <= 2).sort((a, b) => a.remaining - b.remaining).slice(0, 5));
  protected readonly suspendedCompanies = computed(() => (this.companies.value() ?? []).filter(company => company.status === 'Suspended').slice(0, 5));
  protected readonly attentionCount = computed(() => (this.data.value()?.expiredInvitations.length ?? 0)
    + this.lowCapacity().length + this.suspendedCompanies().length + (this.support.summary.value()?.pendientes ? 1 : 0));
  protected readonly maxMonth = computed(() => Math.max(1, ...(this.data.value()?.createdPerMonth.map((m) => m.realCount + m.testCount) ?? [1])));
  protected readonly testSpacesOutnumberReal = computed(() => {
    const months = this.data.value()?.createdPerMonth ?? [];
    return months.reduce((total, month) => total + month.testCount, 0) > months.reduce((total, month) => total + month.realCount, 0);
  });
  protected readonly expiredNames = computed(() => this.data.value()?.expiredInvitations.map((c) => c.name).join(', ') ?? '');

  protected attentionIcon(type: string) {
    return type === 'support' ? this.icons.mail : type === 'invitations' ? this.icons.clock
      : type === 'capacity' ? this.icons.users : type === 'suspended' ? this.icons.ban : this.icons.warning;
  }
  protected attentionRoute(item: { type: string; targetId: string | null }): string[] {
    return item.type === 'support' ? ['/admin/soporte', item.targetId ?? ''] : ['/plataforma/empresas', item.targetId ?? ''];
  }

  protected setPeriod(period: '1d' | '7d' | '30d'): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { periodo: period }, queryParamsHandling: 'merge' });
  }

  protected async resendExpired(): Promise<void> {
    const companies = this.data.value()?.expiredInvitations ?? [];
    if (!companies.length) return;
    const choice = await this.dialogs.confirm({
      title: `Reenviar ${companies.length} invitaciones vencidas`,
      message: `Se enviará una nueva invitación de propietario a: ${companies.map(company => company.name).join(', ')}.`,
      tone: 'warning', confirmText: `Reenviar las ${companies.length}`, cancelText: 'Cancelar',
    });
    if (choice !== 'confirm') return;
    try {
      await Promise.all(companies.map(company => firstValueFrom(this.api.sendInvitation(company.id, {
        fullName: company.ownerName, email: company.ownerEmail, role: 'CompanyOwner', message: null,
      }))));
      this.toaster.show(`Se reenviaron ${companies.length} invitaciones.`);
      this.data.reload();
    } catch {
      this.toaster.show('No se pudieron reenviar todas las invitaciones. Revisa la bandeja.', 'err');
    }
  }

  protected monthName(month: number): string {
    return MONTHS[month - 1];
  }

  protected companyInitials(name: string): string { return name.split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0]).join('').toUpperCase(); }
  protected usage(company: { users: number; pendingInvitations: number; userLimit: number | null }): number {
    return company.userLimit ? Math.min(100, Math.round((company.users + company.pendingInvitations) / company.userLimit * 100)) : 0;
  }
  private isTestCompany(company: { slug: string; name: string }): boolean {
    const name = company.name.toLocaleLowerCase('es');
    return company.slug.startsWith('ws-prueba-e2e') || company.slug.startsWith('ws-ferreteria-e2e') || name.includes('e2e');
  }
  protected ticketLabel(status: TicketStatus): string { return status === 'EsperandoRespuesta' ? 'Esperando cliente' : STATUS_LABELS[status]; }
  protected ticketTone(status: TicketStatus): string { return STATUS_TONES[status]; }
  protected relativeTime(value: string): string {
    const minutes = Math.max(0, Math.floor((Date.now() - new Date(value).getTime()) / 60_000));
    if (minutes < 60) return 'hace ' + minutes + ' min';
    if (minutes < 1440) return 'hace ' + Math.floor(minutes / 60) + ' h';
    return 'hace ' + Math.floor(minutes / 1440) + ' d';
  }
  protected translateRoles(value: string): string { return translatePlatformRoles(value); }
  protected relativeAuditTime(value: string): string {
    const date = new Date(value);
    const today = new Date();
    const todayKey = today.toLocaleDateString('en-CA', { timeZone: 'America/Guayaquil' });
    const dateKey = date.toLocaleDateString('en-CA', { timeZone: 'America/Guayaquil' });
    const yesterday = new Date(today.getTime() - 86_400_000).toLocaleDateString('en-CA', { timeZone: 'America/Guayaquil' });
    const time = new Intl.DateTimeFormat('es-EC', { hour: '2-digit', minute: '2-digit', timeZone: 'America/Guayaquil' }).format(date);
    return dateKey === todayKey ? 'hoy ' + time : dateKey === yesterday ? 'ayer ' + time : new Intl.DateTimeFormat('es-EC', { day: 'numeric', month: 'short', timeZone: 'America/Guayaquil' }).format(date) + ' ' + time;
  }
}
