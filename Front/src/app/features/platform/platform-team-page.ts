import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { Api } from '../../api/core';
import type { CompanyRole } from '../../interfaces/auth';
import { CompanyLogo } from '../../layout/shared/brand';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { Loading, LoadError, PageHeader, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';

interface OperationalMember {
  userId: string;
  fullName: string;
  email: string;
  role: CompanyRole;
  roleName: string;
  jobTitle?: string;
  status: 'Active' | 'Inactive';
  lastAccessAt?: string;
  manageable: boolean;
  branchIds: string[];
  exceptions: Record<string, boolean>;
}

interface TeamAccess {
  company: { name: string; logoInitials: string; logoBackground: string; status: string };
  members: OperationalMember[];
  branches: { id: string; name: string }[];
  editablePermissions: string[];
  modules: { module: string; label: string; description: string; enabled: boolean; core: boolean; inPlan: boolean }[];
  invitations: { id: string; fullName: string; email: string; role: CompanyRole; expiresAt: string; branchIds: string[] }[];
  roles: { role: CompanyRole; label: string; permissions: string[] }[];
}

const modules: Record<string, string> = {
  Home: 'Inicio', Calendar: 'Calendario', Inventory: 'Inventario', Tools: 'Herramientas',
  Purchases: 'Compras', CustomerOrders: 'Pedidos', Sales: 'Ventas', Customers: 'Clientes',
  Service: 'Servicio técnico', Visits: 'Visitas en sitio', Reports: 'Reportes', Team: 'Equipo',
};
const actions: Record<string, string> = {
  View: 'Ver', Create: 'Crear', Edit: 'Editar', Delete: 'Eliminar', Approve: 'Aprobar', Export: 'Exportar',
};
type TeamAction = 'invite' | 'status' | 'assignment' | 'permissions';

@Component({
  selector: 'nx-platform-team',
  imports: [CompanyLogo, DatePipe, FormsModule, Loading, LoadError, LucideDynamicIcon, Modal, PageHeader, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (!embedded()) { <a routerLink="/plataforma/empresas" class="btn btn-sm btn-ghost mb-2"><svg [lucideIcon]="icons.back" aria-hidden="true"></svg>Empresas</a> }
    @if (team.hasValue()) {
      @let data = team.value();
      @if (modulesOnly()) {
        <section class="card module-list">
          <header class="card-hd"><h2>Módulos y funciones</h2>
            <button class="btn btn-secondary" [disabled]="data.company.status === 'Archived'" (click)="openModules(data.modules)">Configurar módulos</button>
          </header>
          @for (item of data.modules; track item.module) {
            <article class="access-member">
              <div class="access-person"><strong>{{ item.label }}</strong><small>{{ item.description }}</small></div>
              <span class="access-role" [attr.data-tone]="item.enabled ? 'green' : 'amber'">{{ item.core ? 'Esencial' : item.enabled ? 'Activo' : item.inPlan ? 'Desactivado' : 'No incluido en su plan' }}</span>
            </article>
          }
        </section>
      } @else {
      <nx-page-header [title]="embedded() ? 'Usuarios y accesos' : 'Equipo y permisos'" [subtitle]="data.company.name" [icon]="icons.users">
        <nx-company-logo [initials]="data.company.logoInitials" [background]="data.company.logoBackground" />
        <button class="btn btn-secondary" [disabled]="data.company.status !== 'Active'" (click)="openAction('invite')"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Invitar persona</button>
      </nx-page-header>
      <section class="team-summary" aria-label="Resumen de accesos">
        <article data-tone="green"><strong>{{ activeCount() }}</strong> Accesos activos</article>
        <article data-tone="amber"><strong>{{ data.invitations.length }}</strong> Invitaciones pendientes</article>
        <article data-tone="red"><strong>{{ data.members.length - activeCount() }}</strong> Accesos retirados</article>
      </section>
      @if (!embedded()) {
      <section class="card access-card mb-4" aria-label="Administración de la empresa">
        <header class="card-hd"><span class="access-icon" data-tone="blue"><svg [lucideIcon]="icons.building" aria-hidden="true"></svg></span><h2>Administración de la empresa</h2></header>
        <div class="card-bd member-actions">
          <button class="btn btn-secondary" [disabled]="data.company.status === 'Archived'" (click)="openModules(data.modules)"><svg [lucideIcon]="icons.grid" aria-hidden="true"></svg>Configurar módulos</button>
        </div>
      </section>
      }
      <section class="card access-card">
        <header class="card-hd"><span class="access-icon" data-tone="blue"><svg [lucideIcon]="icons.shield" aria-hidden="true"></svg></span>
          <h2>Personas de la empresa · {{ filtered().length }}</h2>
          <a class="btn btn-sm btn-secondary" [routerLink]="['/plataforma/empresas', company()]" [queryParams]="{ seccion: 'invitaciones' }">Invitaciones</a>
        </header>
        <div class="card-bd">
          <label class="field"><span>Estado del acceso</span>
            <select class="input" [ngModel]="accessFilter()" (ngModelChange)="accessFilter.set($event)">
              <option value="">Todos</option><option value="Active">Activos</option><option value="Inactive">Retirados</option>
            </select>
          </label>
          <label class="field"><span>Buscar personas</span><input class="input" type="search" placeholder="Nombre, correo o rol" [ngModel]="query()" (ngModelChange)="query.set($event)" /></label>
          @if (data.company.status !== 'Active') { <p class="text-err">La empresa debe estar activa para cambiar roles.</p> }
        </div>
        <div class="member-grid" [class.rows]="embedded()">
        @for (member of filtered(); track member.userId) {
          <article class="access-member">
            <span class="access-avatar" aria-hidden="true">{{ initials(member.fullName) }}</span>
            <div class="access-person">
              <div class="access-identity"><strong>{{ member.fullName }}</strong><span class="access-role" data-tone="violet">{{ member.roleName }}</span></div>
              <small>{{ member.email }}</small>
              @if (member.jobTitle) { <small>{{ member.jobTitle }}</small> }
              @if (member.branchIds.length) { <small>{{ branchNames(member.branchIds) }}</small> }
              <small>Último acceso · {{ member.lastAccessAt ? (member.lastAccessAt | date: 'dd/MM/yyyy HH:mm') : 'Sin registro' }}</small>
            </div>
            <span class="access-role" [attr.data-tone]="member.status === 'Active' ? 'green' : 'red'">{{ member.status === 'Active' ? 'Activo' : 'Acceso retirado' }}</span>
            @if (member.manageable) {
              <div class="member-actions">
                @if (member.status === 'Active') {
                  <button class="btn btn-sm btn-secondary" [disabled]="data.company.status !== 'Active'" (click)="edit(member)">Cambiar rol</button>
                  <button class="btn btn-sm btn-secondary" [disabled]="data.company.status !== 'Active'" (click)="openAction('permissions', member)">Excepciones @if (exceptionCount(member)) { ({{ exceptionCount(member) }}) }</button>
                  <a class="btn btn-sm btn-secondary" routerLink="/plataforma/contrasenas" [queryParams]="{ empresa: company(), cuenta: member.email }">Restablecer contraseña</a>
                }
                <button class="btn btn-sm btn-secondary" (click)="openAction('assignment', member)">Cargo y sucursales</button>
                <button class="btn btn-sm btn-secondary" (click)="openAction('status', member)">{{ member.status === 'Active' ? 'Retirar acceso' : 'Restaurar acceso' }}</button>
              </div>
            }
          </article>
        } @empty {
          <p class="card-bd muted">No hay personas que coincidan con la búsqueda.</p>
        }
        </div>
      </section>
      @if (data.invitations.length) {
        <section class="card access-card mt-4">
          <header class="card-hd"><span class="access-icon" data-tone="amber"><svg [lucideIcon]="icons.mail" aria-hidden="true"></svg></span><h2>Invitaciones pendientes</h2></header>
          @for (invitation of data.invitations; track invitation.id) {
            <article class="access-member">
              <div class="access-person"><strong>{{ invitation.fullName }}</strong><small>{{ invitation.email }} · {{ roleLabel(invitation.role) }} · Vence el {{ invitation.expiresAt | date: 'dd/MM/yyyy' }}</small></div>
              <button class="btn btn-sm btn-secondary" (click)="openAction('invite'); name = invitation.fullName; email = invitation.email; inviteRole = invitation.role; branchIds = invitation.branchIds">Reenviar</button>
            </article>
          }
        </section>
      }
      }
    } @else if (team.error()) {
      <nx-load-error message="No pudimos cargar los roles de la empresa."><button class="btn btn-secondary" (click)="team.reload()">Reintentar</button></nx-load-error>
    } @else { <nx-loading /> }

    @if (editing(); as member) {
      <nx-modal title="Cambiar rol operativo" (closed)="editing.set(null)">
        <div class="access-target">
          <span class="access-avatar" aria-hidden="true">{{ initials(member.fullName) }}</span>
          <div class="access-person">
            <strong>{{ member.fullName }}</strong>
            <small>{{ member.email }}</small>
            @if (member.jobTitle) { <small>{{ member.jobTitle }}</small> }
          </div>
          <span class="access-role" data-tone="violet">Rol actual · {{ member.roleName }}</span>
        </div>
        <fieldset class="access-options">
          <legend>Nuevo rol</legend>
          @for (option of (team.hasValue() ? team.value().roles : []); track option.role) {
            <label [class.selected]="role() === option.role">
              <input type="radio" name="platform-role" [value]="option.role" [ngModel]="role()" (ngModelChange)="role.set($event)" />
              <span>{{ option.label }}
                @if (option.role === member.role) { <small>Actual</small> }
              </span>
            </label>
          }
        </fieldset>
        @if (preview().length) {
          <h3 class="access-preview-title">Permisos base del rol seleccionado</h3>
          <div class="access-permissions" aria-label="Permisos del rol">
            @for (permission of preview(); track permission.module) {
              <div><strong>{{ permission.module }}</strong><small>{{ permission.actions.join(', ') }}</small></div>
            }
          </div>
        }
        <div class="field mt-3">
          <label for="platform-role-reason">Motivo del cambio</label>
          <textarea id="platform-role-reason" class="input" maxlength="300" [(ngModel)]="reason" placeholder="Describe por qué necesita el nuevo rol"></textarea>
        </div>
        <p class="muted small mt-2">Se cerrarán las sesiones de esta persona en la empresa para aplicar el cambio.</p>
        @if (error()) { <p role="alert" class="text-err">{{ error() }}</p> }
        <ng-container footer>
          <button type="button" class="btn btn-secondary" [disabled]="busy()" (click)="editing.set(null)">Cancelar</button>
          <button type="button" class="btn btn-primary" [disabled]="busy() || role() === member.role || reason.trim().length < 8" (click)="save(member)">Guardar rol</button>
        </ng-container>
      </nx-modal>
    }
    @if (action(); as kind) {
      <nx-modal [title]="actionTitle()" (closed)="closeAction()">
        @if (target(); as person) {
          <div class="access-target"><span class="access-avatar" aria-hidden="true">{{ initials(person.fullName) }}</span><div class="access-person"><strong>{{ person.fullName }}</strong><small>{{ person.email }} · {{ person.roleName }}</small></div></div>
        }
        @if (kind === 'invite') {
          <label class="field mb-3"><span>Nombre completo</span><input class="input" [(ngModel)]="name" maxlength="150" /></label>
          <label class="field mb-3"><span>Correo</span><input class="input" type="email" [(ngModel)]="email" maxlength="254" /></label>
          <label class="field"><span>Rol inicial</span><select class="input" [(ngModel)]="inviteRole">
            @for (option of (team.hasValue() ? team.value().roles : []); track option.role) { <option [ngValue]="option.role">{{ option.label }}</option> }
          </select></label>
        } @else if (kind === 'permissions') {
          <p class="small muted">Elige qué acciones heredan el rol, cuáles se permiten y cuáles se bloquean. Si bloqueas Ver, se bloquea todo el módulo.</p>
          <label class="field mb-3"><span>Módulo</span>
            <select class="input" [(ngModel)]="permissionModule">
              @for (module of exceptionModules(); track module) { <option [value]="module">{{ moduleLabel(module) }}</option> }
            </select>
          </label>
          <div class="access-exceptions">
            @for (key of exceptionKeys(); track key) {
              <label>
                <span><strong>{{ permissionLabel(key) }}</strong><small>{{ baseAllows(key) ? 'El rol permite esta acción' : 'El rol bloquea esta acción' }}</small></span>
                <select class="input" [ngModel]="exceptions[key] === true ? 'allow' : exceptions[key] === false ? 'deny' : 'inherit'" (ngModelChange)="setException(key, $event)">
                  <option value="inherit">Heredar rol</option><option value="allow">Permitir</option><option value="deny">Bloquear</option>
                </select>
              </label>
            }
          </div>
          <label class="field mt-3"><span>Motivo</span><textarea class="input" maxlength="300" [(ngModel)]="reason"></textarea></label>
        } @else if (kind === 'assignment') {
          <label class="field mb-3"><span>Cargo</span><input class="input" [(ngModel)]="jobTitle" maxlength="100" /></label>
        } @else {
          @if (target()?.status === 'Active') {
            <p>La persona perderá acceso a esta empresa. Su cuenta y su historial se conservan.</p>
          }
          <label class="field"><span>Motivo</span><textarea class="input" maxlength="300" [(ngModel)]="reason"></textarea></label>
        }
        @if ((kind === 'invite' || kind === 'assignment') && team.hasValue() && team.value().branches.length) {
          <fieldset class="access-options mt-3">
            <legend>Sucursales</legend>
            @for (branch of team.value().branches; track branch.id) {
              <label><input type="checkbox" [checked]="branchIds.includes(branch.id)" (change)="setBranch(branch.id, $event)" />{{ branch.name }}</label>
            }
          </fieldset>
        }
        @if (error()) { <p class="text-err" role="alert">{{ error() }}</p> }
        <ng-container footer>
          <button class="btn btn-secondary" [disabled]="busy()" (click)="closeAction()">Cancelar</button>
          <button class="btn" [class.btn-danger]="kind === 'status' && target()?.status === 'Active'" [class.btn-primary]="kind !== 'status' || target()?.status !== 'Active'" [disabled]="busy()" (click)="submitAction(kind)">
            {{ busy() ? 'Guardando…' : kind === 'invite' ? 'Enviar invitación' : kind === 'permissions' ? 'Guardar excepciones' : actionTitle() }}
          </button>
        </ng-container>
      </nx-modal>
    }
    @if (moduleConfig(); as config) {
      <nx-modal title="Configurar módulos" [wide]="true" (closed)="moduleConfig.set(null)">
        <div class="access-exceptions">
          @for (module of config; track module.module) {
            <label>
              <span><strong>{{ module.label }}</strong><small>{{ module.description }}</small></span>
              <span><input type="checkbox" [checked]="enabledModules().includes(module.module)" [disabled]="module.core || !module.inPlan || busy()" (change)="toggleModule(module.module)" /> {{ module.core ? 'Esencial' : module.inPlan ? 'Habilitado' : 'No incluido en su plan' }}</span>
            </label>
          }
        </div>
        <p class="small muted">Guardar cambios cierra las sesiones de la empresa. Compras, pedidos y ventas requieren Inventario.</p>
        <label class="field"><span>Motivo del cambio</span><textarea class="input" maxlength="300" [(ngModel)]="reason"></textarea></label>
        @if (error()) { <p class="text-err" role="alert">{{ error() }}</p> }
        <ng-container footer>
          <button class="btn btn-secondary" [disabled]="busy()" (click)="moduleConfig.set(null)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="busy() || reason.trim().length < 8" (click)="saveModules(config)">Guardar módulos</button>
        </ng-container>
      </nx-modal>
    }
  `,
  styles: [`
    .access-card { border-radius: 12px; }
    .team-summary { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 190px), 1fr)); gap: 12px; margin: 0 0 16px; }
    .team-summary article { display: flex; gap: 10px; align-items: center; padding: 14px; border: 1px solid var(--tone-border, var(--color-line)); background: var(--tone-bg, var(--color-surface)); color: var(--tone-text); border-radius: 12px; }
    .team-summary strong { font-size: 24px; }
    .member-actions { display: flex; flex-wrap: wrap; gap: 6px; }
    .access-exceptions { display: grid; gap: 6px; }
    .access-exceptions label { display: grid; grid-template-columns: minmax(0, 1fr) minmax(125px, 40%); align-items: center; gap: 8px; padding: 6px 9px; border: 1px solid var(--color-line); border-radius: 8px; }
    .access-exceptions small { display: block; color: var(--color-ink-2); }
    .member-grid.rows { grid-template-columns: minmax(0,1fr); }
    .rows .access-person { overflow-wrap:anywhere; }
    .rows .member-actions { flex-wrap:wrap; }
    .access-card .card-hd { flex-wrap:wrap; }
    .member-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 345px), 1fr)); gap: 12px; padding: 0 16px 16px; }
    .member-grid .access-member { flex-wrap: wrap; align-content: start; border: 1px solid var(--color-line); border-radius: 12px; }
    .member-grid .member-actions { flex-basis: 100%; border-top: 1px solid var(--color-line); padding-top: 10px; }
    .access-card h2 { margin: 0; font-size: 15px; }
    .access-icon, .access-avatar { display: grid; place-items: center; flex: none; width: 36px; height: 36px; border-radius: 9px; color: var(--tone-text, var(--color-brand)); background: var(--tone-bg, var(--color-brand-50)); font-weight: 600; }
    .access-icon svg { width: 17px; height: 17px; }
    .access-member { display: flex; gap: .75rem; align-items: center; padding: .85rem 1rem; border-top: 1px solid var(--color-line); }
    .access-person { min-width: 0; flex: 1; overflow-wrap: anywhere; }
    .access-identity, .access-target { display: flex; align-items: center; flex-wrap: wrap; gap: .5rem; }
    .access-target { padding: .75rem; margin-bottom: 1rem; border-radius: 10px; background: var(--color-muted); }
    .access-options { display: grid; grid-template-columns: repeat(auto-fit, minmax(155px, 1fr)); gap: .5rem; border: 0; padding: 0; margin: 0; }
    .access-options legend { font-weight: 600; margin-bottom: .5rem; }
    .access-options label { display: flex; align-items: center; gap: .5rem; min-height: 44px; padding: .5rem; border: 1px solid var(--color-line); border-radius: 9px; cursor: pointer; }
    .access-options label.selected { border-color: var(--color-brand); background: var(--color-brand-50); }
    .access-options input { accent-color: var(--color-brand); }
    .access-options small { display: block; color: var(--color-ink-2); }
    .access-preview-title { margin: .9rem 0 .45rem; font-size: 13px; }
    .access-person small, .access-permissions small { display: block; color: var(--color-ink-3); }
    .access-role { padding: .2rem .55rem; border-radius: 1rem; color: var(--tone-text); background: var(--tone-bg); font-size: 12px; }
    .access-permissions { display: grid; grid-template-columns: repeat(auto-fit, minmax(130px, 1fr)); gap: .5rem; }
    .access-permissions > div { padding: .4rem .6rem; border-radius: .5rem; background: var(--color-muted); font-size: 12px; }
    @media (max-width: 767px) { .access-member { flex-wrap: wrap; } .access-member .btn { min-height: 44px; } }
  `],
})
export class PlatformTeamPage {
  private readonly api = inject(Api);
  private readonly toast = inject(Toaster);
  readonly company = input.required<string>();
  readonly embedded = input(false);
  readonly modulesOnly = input(false);
  readonly changed = output();
  protected readonly accessFilter = signal('');
  protected readonly icons = ICONS;
  protected readonly team = rxResource({ params: this.company, stream: ({ params }) =>
    this.api.get<TeamAccess>('/platform/companies/' + params + '/team'),
  });
  protected readonly editing = signal<OperationalMember | null>(null);
  protected readonly moduleConfig = signal<TeamAccess['modules'] | null>(null);
  protected readonly enabledModules = signal<string[]>([]);
  protected readonly query = signal('');
  protected readonly activeCount = computed(() => this.team.value()?.members.filter(member => member.status === 'Active').length ?? 0);
  protected readonly filtered = computed(() => {
    const normalize = (value: string) => value.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase();
    const query = normalize(this.query().trim());
    return (this.team.value()?.members ?? []).filter(member =>
      (!this.accessFilter() || member.status === this.accessFilter()) &&
      normalize([member.fullName, member.email, member.roleName, member.jobTitle].join(' ')).includes(query));
  });
  protected readonly action = signal<TeamAction | null>(null);
  protected readonly target = signal<OperationalMember | null>(null);
  protected readonly actionTitle = computed(() => this.action() === 'invite' ? 'Invitar persona' :
    this.action() === 'permissions' ? 'Excepciones de permisos' :
    this.action() === 'assignment' ? 'Editar cargo y sucursales' :
    this.target()?.status === 'Active' ? 'Retirar acceso' : 'Restaurar acceso');
  protected name = '';
  protected email = '';
  protected jobTitle = '';
  protected branchIds: string[] = [];
  protected exceptions: Record<string, boolean> = {};
  protected permissionModule = '';
  protected readonly exceptionModules = computed(() => [...new Set((this.team.value()?.editablePermissions ?? []).map(key => key.split('.')[0]))]);
  protected inviteRole: CompanyRole = 'Technician';
  protected readonly role = signal<CompanyRole>('Technician');
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected reason = '';
  protected readonly preview = computed(() => {
    const entries = this.team.hasValue() ? this.team.value().roles.find(role => role.role === this.role())?.permissions ?? [] : [];
    const grouped = new Map<string, string[]>();
    for (const entry of entries) {
      const [module, action] = entry.split('.');
      const group = grouped.get(module) ?? [];
      group.push(actions[action] ?? action);
      grouped.set(module, group);
    }
    return [...grouped].map(([module, actions]) => ({ module: modules[module] ?? module, actions }));
  });

  protected initials(name: string): string {
    return name.trim().split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase();
  }

  protected edit(member: OperationalMember): void {
    this.role.set(member.role);
    this.reason = '';
    this.error.set('');
    this.editing.set(member);
  }

  protected roleLabel(role: CompanyRole): string {
    return this.team.value()?.roles.find(option => option.role === role)?.label ?? role;
  }

  protected openModules(modules: TeamAccess['modules']): void {
    this.reason = '';
    this.error.set('');
    this.enabledModules.set(modules.filter(module => module.enabled).map(module => module.module));
    this.moduleConfig.set(modules);
  }

  protected toggleModule(module: string): void {
    this.enabledModules.update(enabled => enabled.includes(module) ? enabled.filter(key => key !== module) : [...enabled, module]);
  }

  protected async saveModules(config: TeamAccess['modules']): Promise<void> {
    if (this.busy() || this.reason.trim().length < 8) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.api.put<void>('/platform/companies/' + this.company() + '/team/modules', {
        enabled: this.enabledModules(),
        previous: config.filter(module => module.enabled).map(module => module.module),
        reason: this.reason.trim(),
      }));
      this.moduleConfig.set(null);
      this.team.reload();
      this.changed.emit();
      this.toast.show('Módulos de la empresa actualizados.');
    } catch (error) {
      this.error.set(apiMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected branchNames(ids: string[]): string {
    return this.team.value()?.branches.filter(branch => ids.includes(branch.id)).map(branch => branch.name).join(' · ') ?? '';
  }

  protected setBranch(id: string, event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    this.branchIds = checked ? [...this.branchIds, id] : this.branchIds.filter(branch => branch !== id);
  }

  protected openAction(kind: TeamAction, member: OperationalMember | null = null): void {
    this.name = this.email = this.reason = '';
    this.inviteRole = 'Technician';
    this.jobTitle = member?.jobTitle ?? '';
    this.exceptions = { ...member?.exceptions };
    this.permissionModule = this.exceptionModules()[0] ?? '';
    const branches = this.team.value()?.branches ?? [];
    this.branchIds = member?.branchIds ?? (branches.length === 1 ? [branches[0].id] : []);
    this.error.set('');
    this.target.set(member);
    this.action.set(kind);
  }

  protected exceptionCount(member: OperationalMember): number {
    return Object.keys(member.exceptions ?? {}).length;
  }

  protected exceptionKeys(): string[] {
    return (this.team.value()?.editablePermissions ?? []).filter(key => key.startsWith(this.permissionModule + '.'));
  }

  protected moduleLabel(module: string): string { return modules[module] ?? module; }
  protected permissionLabel(key: string): string { return actions[key.split('.')[1]] ?? key; }
  protected baseAllows(key: string): boolean {
    return this.team.value()?.roles.find(option => option.role === this.target()?.role)?.permissions.includes(key) ?? false;
  }

  protected setException(key: string, value: 'inherit' | 'allow' | 'deny'): void {
    if (value === 'inherit') delete this.exceptions[key];
    else this.exceptions[key] = value === 'allow';
  }

  protected closeAction(): void {
    this.action.set(null);
    this.target.set(null);
  }

  protected async submitAction(kind: TeamAction): Promise<void> {
    if (this.busy()) return;
    const member = this.target();
    const path = '/platform/companies/' + this.company() + '/team';
    if (kind !== 'invite' && !member) return;
    this.error.set('');
    this.busy.set(true);
    try {
      if (kind === 'invite') {
        await firstValueFrom(this.api.post<void>(path + '/invitations', { name: this.name, email: this.email, role: this.inviteRole, branchIds: this.branchIds }));
      } else if (member) {
        const body = kind === 'permissions' ? { exceptions: this.exceptions, reason: this.reason } :
          kind === 'assignment' ? { jobTitle: this.jobTitle, branchIds: this.branchIds } :
          { active: member.status !== 'Active', reason: this.reason };
        await firstValueFrom(this.api.put<void>(path + '/' + member.userId + '/' + kind, body));
      }
      this.closeAction();
      this.team.reload();
      this.changed.emit();
      this.toast.show(kind === 'invite' ? 'Invitación enviada.' :
        kind === 'permissions' ? 'Excepciones guardadas.' :
        kind === 'assignment' ? 'Asignación actualizada.' : 'Acceso actualizado.');
    } catch (error) {
      if (kind === 'invite') this.team.reload();
      this.error.set(apiMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected async save(member: OperationalMember): Promise<void> {
    if (this.busy() || this.role() === member.role || this.reason.trim().length < 8) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.api.put<void>('/platform/companies/' + this.company() + '/team/' + member.userId + '/role', {
        expectedRole: member.role, role: this.role(), reason: this.reason.trim(),
      }));
      this.editing.set(null);
      this.team.reload();
      this.changed.emit();
      this.toast.show('Rol operativo actualizado.');
    } catch (error) {
      this.error.set(apiMessage(error));
    } finally {
      this.busy.set(false);
    }
  }
}
