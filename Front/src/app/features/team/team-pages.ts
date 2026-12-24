import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { TeamApi } from '../../api/team';
import { AuthStore } from '../../core/auth/auth-store';
import type { CompanyRole, Module } from '../../interfaces/auth';
import type { InvitationStatus, WorkTeam } from '../../interfaces/team';
import { ICONS } from '../../shared/icons';
import { MONTHS_SHORT, StatusLook } from '../../shared/labels';
import { EmptyState, Kpi, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';
import { InviteDialog, ROLE_HINTS, TeamDialog } from './team-dialogs';

const INVITATION_STATUS: Record<InvitationStatus, StatusLook> = {
  Pending: { label: 'Pendiente', tone: 'warn', icon: ICONS.clock },
  Accepted: { label: 'Aceptada', tone: 'ok', icon: ICONS.ok },
  Expired: { label: 'Vencida', tone: 'err', icon: ICONS.warning },
  Revoked: { label: 'Revocada', tone: 'neutral', icon: ICONS.closed },
};

function max(list: { value: number }[]): number {
  return Math.max(1, ...list.map((x) => x.value));
}

@Component({
  selector: 'nx-team-summary-page',
  imports: [MobileFilters, PageHeader, Kpi, Loading, LoadError, InviteDialog, FormsModule, RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Resumen del equipo" subtitle="Personas, equipos de trabajo e invitaciones" [icon]="icons.shield">
      @if (auth.can('Team', 'Create')) {
        <button class="btn btn-primary" (click)="inviting.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Invitar colaboradores</button>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <div class="field">
        <label for="ts1">Sucursal</label>
        <select id="ts1" class="input" [ngModel]="branchId()" (ngModelChange)="branchId.set($event)">
          <option value="">Todas</option>
          @for (b of options.value()?.branches; track b.id) {
            <option [value]="b.id">{{ b.name }}</option>
          }
        </select>
      </div>
    </div>
    @if (summary.isLoading() && !summary.hasValue()) {
      <nx-loading />
    } @else if (summary.error()) {
      <nx-load-error message="No pudimos cargar el resumen del equipo." />
    } @else if (summary.value(); as s) {
      <div class="mb-4 grid grid-cols-4 gap-4 max-xl:grid-cols-2">
        <a class="kpi" routerLink="/app/equipo/usuarios"><nx-kpi label="Usuarios activos" [value]="s.active" [icon]="icons.users" [hint]="s.inactive + ' inactivo(s)'" /></a>
        <a class="kpi" routerLink="/app/equipo/invitaciones"><nx-kpi label="Invitaciones pendientes" [value]="s.pendingInvitations" [icon]="icons.mail" [hint]="s.expiredInvitations + ' vencida(s)'" /></a>
        <a class="kpi" routerLink="/app/equipo/equipos"><nx-kpi label="Equipos de trabajo" [value]="s.teams" [icon]="icons.shield" [hint]="s.branches + ' sucursales'" /></a>
        <a class="kpi" routerLink="/app/equipo/roles"><nx-kpi label="Roles en uso" [value]="s.byRole.length" [icon]="icons.lock" hint="Roles estándar de Nexo Gestión" /></a>
      </div>
      <div class="grid grid-cols-3 gap-4 max-xl:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Usuarios por rol</h3></div>
          <div class="card-bd">
            @for (v of s.byRole; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,150px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="(v.value / max(s.byRole)) * 100"></i></div><b class="num">{{ v.value }}</b>
              </div>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Usuarios por sucursal</h3></div>
          <div class="card-bd">
            @for (v of s.byBranch; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,150px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="(v.value / max(s.byBranch)) * 100"></i></div><b class="num">{{ v.value }}</b>
              </div>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Invitaciones aceptadas por mes</h3></div>
          <div class="card-bd">
            <div class="flex h-36 items-end gap-3" role="img" aria-label="Invitaciones aceptadas en los últimos 6 meses">
              @for (m of s.acceptedByMonth; track m.name) {
                <div class="flex flex-1 flex-col items-center gap-1">
                  <span class="small">{{ m.value }}</span>
                  <div class="w-1/2 rounded-t bg-brand" [style.height.px]="(m.value / max(s.acceptedByMonth)) * 90 + 2"></div>
                  <span class="small muted">{{ month(m.name) }}</span>
                </div>
              }
            </div>
          </div>
        </section>
      </div>
    }
    @if (inviting()) {
      <nx-invite-dialog (closed)="inviting.set(false)" (saved)="inviting.set(false); summary.reload()" />
    }
  `,
})
export class TeamSummaryPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(TeamApi);
  protected readonly icons = ICONS;
  protected readonly max = max;
  protected readonly branchId = signal('');
  protected readonly inviting = signal(false);
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly summary = rxResource({ params: () => this.branchId(), stream: ({ params }) => this.api.summary(params || undefined) });

  protected month(key: string): string {
    return MONTHS_SHORT[Number(key.split('-')[1]) - 1];
  }
}

@Component({
  selector: 'nx-teams-page',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, EmptyState, TeamDialog, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Equipos de trabajo" subtitle="Cada equipo pertenece a una sucursal y tiene un supervisor" [icon]="icons.shield">
      @if (auth.can('Team', 'Create')) {
        <button class="btn btn-primary" (click)="editing.set('new')"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Crear equipo</button>
      }
    </nx-page-header>
    @if (teams.isLoading() && !teams.hasValue()) {
      <nx-loading />
    } @else if (teams.error()) {
      <nx-load-error message="No pudimos cargar los equipos." />
    } @else if (teams.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Equipo y permisos" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="user">Equipo</th><th data-rt="secundario">Sucursal</th><th data-rt="dato">Supervisor</th><th data-rt="dato">Integrantes</th><th data-rt="importe" class="num">Personas</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
          <tbody>
            @for (t of teams.value(); track t.id) {
              <tr>
                <td data-label="Equipo"><b>{{ t.name }}</b></td>
                <td data-label="Sucursal">{{ t.branch }}</td>
                <td data-label="Supervisor">{{ t.supervisor }}</td>
                <td data-label="Integrantes" class="small">{{ memberNames(t) || '—' }}</td>
                <td data-label="Personas" class="num">{{ t.members.length }}</td>
                <td data-label="Acciones">
                  @if (auth.can('Team', 'Edit')) {
                    <button class="btn btn-sm btn-secondary" (click)="editing.set(t)">Editar</button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
      <p class="small muted">Una persona puede pertenecer a varios equipos y sucursales, siempre dentro de las empresas a las que fue invitada.</p>
    } @else {
      <div class="card"><nx-empty [icon]="icons.shield" title="Aún no hay equipos de trabajo" /></div>
    }
    @if (editing(); as e) {
      <nx-team-dialog [team]="e === 'new' ? null : e" (closed)="editing.set(null)" (saved)="editing.set(null); teams.reload()" />
    }
  `,
})
export class TeamsPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(TeamApi);
  protected readonly icons = ICONS;
  protected readonly teams = rxResource({ stream: () => this.api.teams() });
  protected readonly editing = signal<WorkTeam | 'new' | null>(null);

  protected memberNames(t: WorkTeam): string {
    return t.members.map((m) => m.name).join(', ');
  }
}

@Component({
  selector: 'nx-invitations-page',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, EmptyState, StatusBadge, InviteDialog, LucideDynamicIcon, DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Invitaciones" subtitle="Pendientes, aceptadas, vencidas o revocadas" [icon]="icons.mail">
      @if (auth.can('Team', 'Create')) {
        <button class="btn btn-primary" (click)="inviting.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Invitar colaboradores</button>
      }
    </nx-page-header>
    @let remaining = options.value()?.quota?.remaining;
    @if (typeof remaining === 'number' && remaining <= 2) {
      <div class="alert alert-warn mb-3" role="status">
        <svg [lucideIcon]="icons.warning" aria-hidden="true"></svg>
        <div>{{ remaining === 0 ? 'No quedan cupos para invitar.' : remaining === 1 ? 'Queda 1 cupo para invitar.' : 'Quedan 2 cupos para invitar.' }}
          @let quota = options.value()!.quota;
          @if (quota.state === 'Grace' && quota.graceEndsAt) { Pasaste el límite de tu plan: tienes hasta el {{ quota.graceEndsAt | date: 'dd/MM/yyyy' }} para sumar a alguien más. }
          @if (quota.state === 'GraceEnded') { Nadie pierde acceso, pero tu plan no admite más personas. }
          <a routerLink="/app/configuracion/plan">Mejorar mi plan</a>
        </div>
      </div>
    }
    @if (invitations.isLoading() && !invitations.hasValue()) {
      <nx-loading />
    } @else if (invitations.error()) {
      <nx-load-error message="No pudimos cargar las invitaciones." />
    } @else if (invitations.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Equipo y permisos" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="user">Correo</th><th data-rt="secundario">Rol</th><th data-rt="dato">Sucursales</th><th data-rt="dato">Enviada</th><th data-rt="dato" data-rt-icon="calendar">Vence</th><th data-rt="estado">Estado</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
          <tbody>
            @for (i of invitations.value(); track i.id) {
              <tr>
                <td data-label="Correo"><b>{{ i.email }}</b>@if (i.invitedBy) {<span class="sub">Invitó {{ i.invitedBy }}</span>}</td>
                <td data-label="Rol">{{ i.roleName }}</td>
                <td data-label="Sucursales">{{ i.branches.join(', ') }}</td>
                <td data-label="Enviada" class="whitespace-nowrap">{{ i.sentAt | date: 'dd/MM/yyyy HH:mm' }}</td>
                <td data-label="Vence" class="whitespace-nowrap">{{ i.expiresAt | date: 'dd/MM/yyyy' }}</td>
                <td data-label="Estado"><nx-status [look]="statuses[i.status]" /></td>
                <td data-label="Acciones">
                  @if ((i.status === 'Pending' || i.status === 'Expired') && auth.can('Team', 'Create')) {
                    <div class="flex flex-wrap gap-1">
                      <button class="btn btn-sm btn-secondary" [disabled]="busy()" (click)="run(api.resend(i.id), 'Invitación reenviada a ' + i.email + '.')">Reenviar</button>
                      @if (i.status === 'Pending') {
                        <button class="btn btn-sm btn-ghost text-err" [disabled]="busy()" (click)="run(api.revoke(i.id), 'Invitación revocada.')">Revocar</button>
                      }
                    </div>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card"><nx-empty [icon]="icons.mail" title="Aún no hay invitaciones" /></div>
    }
    @if (inviting()) {
      <nx-invite-dialog (closed)="inviting.set(false)" (saved)="inviting.set(false); invitations.reload(); options.reload()" />
    }
  `,
})
export class InvitationsPage {
  protected readonly auth = inject(AuthStore);
  protected readonly api = inject(TeamApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly statuses = INVITATION_STATUS;
  protected readonly invitations = rxResource({ stream: () => this.api.invitations() });
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly inviting = signal(false);
  protected readonly busy = signal(false);

  protected async run(call: Observable<void>, message: string): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(call, { defaultValue: undefined });
      this.toaster.show(message);
      this.invitations.reload();
      this.options.reload();
    } catch (e) {
      this.toaster.show(apiMessage(e), 'err');
    } finally {
      this.busy.set(false);
    }
  }
}

const ACTIONS: { key: string; label: string }[] = [
  { key: 'View', label: 'Ver' },
  { key: 'Create', label: 'Crear' },
  { key: 'Edit', label: 'Editar' },
  { key: 'Approve', label: 'Aprobar' },
  { key: 'Delete', label: 'Eliminar' },
  { key: 'Export', label: 'Exportar' },
];

const MODULE_LABELS: Record<Module, string> = {
  Home: 'Inicio',
  Calendar: 'Calendario',
  Inventory: 'Inventario',
  Tools: 'Herramientas',
  Purchases: 'Compras',
  CustomerOrders: 'Pedidos de clientes',
  Sales: 'Ventas',
  Customers: 'Clientes',
  Service: 'Servicio técnico',
  Visits: 'Visitas',
  Reports: 'Reportes',
  Team: 'Equipo y permisos',
  Settings: 'Configuración',
};

@Component({
  selector: 'nx-roles-page',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Roles y permisos" subtitle="Permisos por módulo y acción. Quien no tiene «Ver» no ve el módulo en el menú ni puede abrirlo por su dirección." [icon]="icons.lock" />
    @if (roles.isLoading() && !roles.hasValue()) {
      <nx-loading />
    } @else if (roles.error()) {
      <nx-load-error message="No pudimos cargar los roles." />
    } @else if (roles.value(); as list) {
      <div class="mb-3 flex flex-wrap gap-2" role="group" aria-label="Rol">
        @for (r of list; track r.role) {
          <button class="chip" [class.on]="selected() === r.role" [attr.aria-pressed]="selected() === r.role" (click)="selected.set(r.role)">{{ r.roleName }}</button>
        }
      </div>
      @if (current(); as r) {
        <p class="muted mt-0">{{ hints[r.role] ?? (r.role === 'CompanyOwner' ? 'Control total de la empresa, incluida la facturación del plan' : '') }}</p>
        <div class="table-wrap">
          <table nxResponsiveTable="Equipo y permisos" class="data">
            <thead><tr><th data-rt="titulo" data-rt-icon="user">Módulo</th>@for (a of actions; track a.key) {<th data-rt="dato" class="text-center">{{ a.label }}</th>}</tr></thead>
            <tbody>
              @for (m of modules; track m) {
                <tr>
                  <td>{{ moduleLabels[m] }}</td>
                  @for (a of actions; track a.key) {
                    <td class="text-center">
                      @if (allows(r.modules[m], a.key)) {
                        <svg [lucideIcon]="icons.check" class="inline size-4 text-ok" aria-label="Permitido"></svg>
                      } @else {
                        <span class="muted" aria-label="Sin permiso">—</span>
                      }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
      <p class="small muted">Los roles son los estándar de Nexo Gestión. Para dar a alguien más o menos acceso, cámbiale el rol en Usuarios.</p>
    }
  `,
})
export class RolesPage {
  private readonly api = inject(TeamApi);
  protected readonly icons = ICONS;
  protected readonly hints = ROLE_HINTS;
  protected readonly actions = ACTIONS;
  protected readonly moduleLabels = MODULE_LABELS;
  protected readonly modules = Object.keys(MODULE_LABELS) as Module[];
  protected readonly roles = rxResource({ stream: () => this.api.roles() });
  protected readonly selected = signal<CompanyRole>('Technician');
  protected readonly current = computed(() => this.roles.value()?.find((r) => r.role === this.selected()) ?? null);

  protected allows(value: string | undefined, action: string): boolean {
    return (value ?? '').split(',').map((x) => x.trim()).includes(action);
  }
}

/** Organigrama: empresa → sucursales → equipos (supervisor e integrantes). */
@Component({
  selector: 'nx-org-chart-page',
  imports: [PageHeader, Loading, LoadError, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Organigrama" subtitle="Empresa → sucursales → equipos → supervisor → integrantes" [icon]="icons.users" />
    @if (teams.isLoading() && !teams.hasValue()) {
      <nx-loading />
    } @else if (teams.error()) {
      <nx-load-error message="No pudimos cargar el organigrama." />
    } @else {
      <div class="flex flex-col gap-4">
        @for (b of byBranch(); track b.id) {
          <section class="card">
            <div class="card-hd"><h3 class="flex items-center gap-2"><svg [lucideIcon]="icons.building" class="size-4" aria-hidden="true"></svg>{{ b.name }}</h3><span class="end small muted">{{ b.teams.length }} equipo(s)</span></div>
            <div class="card-bd grid grid-cols-3 gap-3 max-xl:grid-cols-2 max-md:grid-cols-1">
              @for (t of b.teams; track t.id) {
                <div class="rounded-xl border border-line p-3">
                  <b class="flex items-center gap-1.5"><svg [lucideIcon]="icons.users" class="size-4" aria-hidden="true"></svg>{{ t.name }}</b>
                  <span class="badge tone-brand mt-2">Supervisor: {{ t.supervisor }}</span>
                  <div class="mt-2 flex flex-wrap gap-1.5">
                    @for (m of t.members; track m.id) {
                      <span class="badge tone-neutral">{{ m.name }}</span>
                    } @empty {
                      <span class="small muted">Sin integrantes</span>
                    }
                  </div>
                </div>
              } @empty {
                <p class="small muted m-0">Esta sucursal aún no tiene equipos.</p>
              }
            </div>
          </section>
        }
      </div>
    }
  `,
})
export class OrgChartPage {
  private readonly api = inject(TeamApi);
  protected readonly icons = ICONS;
  protected readonly teams = rxResource({ stream: () => this.api.teams() });
  private readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly byBranch = computed(() =>
    (this.options.value()?.branches ?? []).map((b) => ({ ...b, teams: (this.teams.value() ?? []).filter((t) => t.branchId === b.id) })),
  );
}

