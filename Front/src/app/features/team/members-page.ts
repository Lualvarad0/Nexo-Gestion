import { ResponsiveTable } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { TeamApi } from '../../api/team';
import { AuthStore } from '../../core/auth/auth-store';
import type { Member, MembershipStatus } from '../../interfaces/team';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';
import { InviteDialog, MemberDialog } from './team-dialogs';

@Component({
  selector: 'nx-members-page',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, EmptyState, Modal, InviteDialog, MemberDialog, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Usuarios" subtitle="Colaboradores activos e inactivos de la empresa" [icon]="icons.users">
      @if (auth.can('Team', 'Create')) {
        <button class="btn btn-primary" (click)="inviting.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Invitar colaboradores</button>
      }
    </nx-page-header>
    <nav class="tabs" aria-label="Estado">
      <button [class.on]="status() === 'Active'" (click)="status.set('Active')">Activos</button>
      <button [class.on]="status() === 'Inactive'" (click)="status.set('Inactive')">Inactivos</button>
    </nav>
    @if (members.isLoading() && !members.hasValue()) {
      <nx-loading />
    } @else if (members.error()) {
      <nx-load-error message="No pudimos cargar los usuarios." />
    } @else if (members.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Usuarios" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="user">Usuario</th><th data-rt="estado">Rol</th><th data-rt="secundario">Sucursales</th><th data-rt="dato">Equipos</th><th data-rt="dato" data-rt-icon="user">Responsable</th><th data-rt="dato">Último acceso</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
          <tbody>
            @for (m of members.value(); track m.userId) {
              <tr>
                <td data-label="Usuario">
                  <div class="flex items-center gap-2.5">
                    <span class="grid size-9 flex-none place-items-center rounded-full bg-brand-50 text-[12px] font-semibold text-brand-hover" aria-hidden="true">{{ m.initials }}</span>
                    <span><b>{{ m.fullName }}</b>@if (m.isMe) {<span class="badge tone-brand ml-1.5">Tú</span>}<span class="sub">{{ m.email }}{{ m.jobTitle ? ' · ' + m.jobTitle : '' }}</span></span>
                  </div>
                </td>
                <td data-label="Rol">{{ m.roleName }}</td>
                <td data-label="Sucursales">{{ names(m.branches) || 'Todas' }}</td>
                <td data-label="Equipos">{{ names(m.teams) || '—' }}</td>
                <td data-label="Responsable">{{ m.supervisor ?? '—' }}</td>
                <td data-label="Último acceso" class="whitespace-nowrap">{{ m.lastAccessAt ? (m.lastAccessAt | date: 'dd/MM/yyyy HH:mm') : 'Nunca' }}</td>
                <td data-label="Acciones">
                  @if (auth.can('Team', 'Edit')) {
                    <div class="flex flex-wrap gap-1">
                      <button class="btn btn-sm btn-secondary" (click)="editing.set(m)">Editar</button>
                      @if (!m.isOwner && !m.isMe) {
                        <button class="btn btn-sm btn-ghost" [class.text-err]="m.status === 'Active'" (click)="toggling.set(m)">{{ m.status === 'Active' ? 'Desactivar' : 'Reactivar' }}</button>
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
      <div class="card"><nx-empty [icon]="icons.users" [title]="status() === 'Active' ? 'Sin usuarios activos' : 'No hay usuarios inactivos'" /></div>
    }

    @if (inviting()) {
      <nx-invite-dialog (closed)="inviting.set(false)" (saved)="inviting.set(false)" />
    }
    @if (editing(); as m) {
      <nx-member-dialog [member]="m" (closed)="editing.set(null)" (saved)="editing.set(null); members.reload()" />
    }
    @if (toggling(); as m) {
      <nx-modal [title]="(m.status === 'Active' ? 'Desactivar a ' : 'Reactivar a ') + m.fullName" (closed)="toggling.set(null)">
        <p class="m-0">{{ m.status === 'Active' ? 'No podrá ingresar a la empresa y se cerrarán sus sesiones abiertas. Su historial se conserva.' : 'Recuperará el acceso con su rol anterior (' + m.roleName + ').' }}</p>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="toggling.set(null)">Cancelar</button>
          <button class="btn" [class.btn-danger]="m.status === 'Active'" [class.btn-primary]="m.status !== 'Active'" [disabled]="busy()" (click)="toggle(m)">
            {{ m.status === 'Active' ? 'Desactivar usuario' : 'Reactivar usuario' }}
          </button>
        </ng-container>
      </nx-modal>
    }
  `,
})
export class MembersPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(TeamApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly status = signal<MembershipStatus>('Active');
  protected readonly members = rxResource({ params: () => this.status(), stream: ({ params }) => this.api.members(params) });
  protected readonly inviting = signal(false);
  protected readonly editing = signal<Member | null>(null);
  protected readonly toggling = signal<Member | null>(null);
  protected readonly busy = signal(false);

  protected names(list: { name: string }[]): string {
    return list.map((x) => x.name).join(', ');
  }

  protected async toggle(m: Member): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.setStatus(m.userId, m.status !== 'Active'), { defaultValue: undefined });
      this.toaster.show(`${m.fullName}: ${m.status === 'Active' ? 'desactivado' : 'reactivado'}.`);
      this.toggling.set(null);
      this.members.reload();
    } catch (e) {
      this.toaster.show(apiMessage(e), 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
