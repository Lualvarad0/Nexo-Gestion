import { ChangeDetectionStrategy, Component, OnInit, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { TeamApi } from '../../api/team';
import { RouterLink } from '@angular/router';
import type { CompanyRole } from '../../interfaces/auth';
import type { Member, WorkTeam } from '../../interfaces/team';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { Loading, Steps, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';

/** Rol con su descripción corta para elegir al invitar o al cambiar el rol. */
export const ROLE_HINTS: Partial<Record<CompanyRole, string>> = {
  CompanyAdmin: 'Administra usuarios, permisos y configuración',
  GeneralManager: 'Ve todas las áreas de la empresa',
  Supervisor: 'Coordina equipos y aprueba operaciones',
  Sales: 'Ventas, clientes, pedidos y visitas',
  Inventory: 'Productos, stock, compras y herramientas',
  Technician: 'Servicio técnico y herramientas',
  FieldStaff: 'Visitas a clientes desde el celular',
  ReadOnly: 'Solo consulta reportes',
};

function toggle(list: string[], id: string): string[] {
  return list.includes(id) ? list.filter((x) => x !== id) : [...list, id];
}

/** Invitar colaboradores en tres pasos: correos, rol y sucursales, revisión. */
@Component({
  selector: 'nx-invite-dialog',
  imports: [Modal, Loading, Steps, FormsModule, LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal title="Invitar colaboradores" subtitle="Cada persona recibe su propio enlace por correo, válido por 7 días" [wide]="true" (closed)="closed.emit()">
      <nx-steps [names]="['Correos', 'Rol y sucursales', 'Revisar y enviar']" [current]="step()" />
      @if (error(); as e) {
        <div class="alert alert-err mt-3" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
      }
      @if (options.value(); as opt) {
        @if (typeof opt.quota?.remaining === 'number' && opt.quota.remaining <= 2) {
          <div class="alert alert-warn mt-3" role="status">
            <svg [lucideIcon]="icons.warning" aria-hidden="true"></svg>
            <div>
              <strong>{{ opt.quota.remaining === 0 ? 'No quedan cupos para invitar.' : opt.quota.remaining === 1 ? 'Queda 1 cupo para invitar.' : 'Quedan 2 cupos para invitar.' }}</strong>
              <p class="m-0"><a routerLink="/app/configuracion/plan" (click)="closed.emit()">Mejorar mi plan</a> para sumar a más personas.</p>
            </div>
          </div>
        }
        <div class="mt-4">
          @switch (step()) {
            @case (0) {
              <div class="field">
                <label for="iv1">Correos electrónicos <span class="req">*</span></label>
                <textarea id="iv1" class="input" rows="4" placeholder="Uno por línea o separados por coma" [(ngModel)]="emailsText"></textarea>
                <span class="small muted">{{ emails().length }} correo(s) válido(s). Solo tendrán acceso a esta empresa.</span>
              </div>
              @if (emails().length === 1) {
                <div class="field mt-3"><label for="iv2">Nombre (opcional)</label><input id="iv2" class="input" [(ngModel)]="fullName" /></div>
              }
            }
            @case (1) {
              <fieldset class="field">
                <legend class="mb-1.5 text-[13px] font-medium">Rol</legend>
                <div class="grid grid-cols-2 gap-2 max-md:grid-cols-1">
                  @for (r of opt.roles; track r.role) {
                    @if (r.assignable) {
                      <label class="flex cursor-pointer items-start gap-2.5 rounded-lg border border-line p-2.5" [class.border-brand]="role === r.role">
                        <input type="radio" name="iv-role" class="mt-0.5" [value]="r.role" [(ngModel)]="role" />
                        <span><b class="block text-[13px]">{{ r.name }}</b><span class="small muted">{{ hints[r.role] }}</span></span>
                      </label>
                    }
                  }
                </div>
              </fieldset>
              <fieldset class="field mt-4">
                <legend class="mb-1.5 text-[13px] font-medium">Sucursales <span class="req">*</span></legend>
                <div class="flex flex-wrap gap-2">
                  @for (b of opt.branches; track b.id) {
                    <button class="chip" [class.on]="branchIds.includes(b.id)" [attr.aria-pressed]="branchIds.includes(b.id)" (click)="branchIds = toggle(branchIds, b.id)">{{ b.name }}</button>
                  }
                </div>
              </fieldset>
              <div class="field mt-4"><label for="iv3">Mensaje (opcional)</label><textarea id="iv3" class="input" rows="2" placeholder="Aparece en el correo de invitación" [(ngModel)]="message"></textarea></div>
            }
            @case (2) {
              <dl class="dl">
                <dt>Correos</dt><dd>{{ emails().join(', ') }}</dd>
                <dt>Rol</dt><dd>{{ roleName(opt.roles) }}</dd>
                <dt>Sucursales</dt><dd>{{ branchNames(opt.branches) }}</dd>
                <dt>Vigencia</dt><dd>7 días</dd>
                @if (message.trim()) {
                  <dt>Mensaje</dt><dd>{{ message }}</dd>
                }
              </dl>
            }
          }
        </div>
      } @else {
        <nx-loading />
      }
      <ng-container footer>
        @if (step() > 0) {
          <button class="btn btn-secondary" (click)="step.set(step() - 1)">Atrás</button>
        } @else {
          <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        }
        @if (step() < 2) {
          <button class="btn btn-primary" [disabled]="!canContinue()" (click)="step.set(step() + 1)">Continuar</button>
        } @else {
          <button class="btn btn-primary" [disabled]="busy()" (click)="send()"><svg [lucideIcon]="icons.send" aria-hidden="true"></svg>Enviar invitaciones</button>
        }
      </ng-container>
    </nx-modal>
  `,
})
export class InviteDialog {
  private readonly api = inject(TeamApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly hints = ROLE_HINTS;
  protected readonly toggle = toggle;
  readonly closed = output();
  readonly saved = output();
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly step = signal(0);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected emailsText = '';
  protected fullName = '';
  protected role: CompanyRole = 'Technician';
  protected branchIds: string[] = [];
  protected message = '';

  protected emails(): string[] {
    return [...new Set(this.emailsText.split(/[\s,;]+/).map((e) => e.trim().toLowerCase()).filter((e) => /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(e)))];
  }

  protected canContinue(): boolean {
    return this.step() === 0 ? this.emails().length > 0 : this.branchIds.length > 0;
  }

  protected roleName(roles: { role: CompanyRole; name: string }[]): string {
    return roles.find((r) => r.role === this.role)?.name ?? this.role;
  }

  protected branchNames(branches: { id: string; name: string }[]): string {
    return branches.filter((b) => this.branchIds.includes(b.id)).map((b) => b.name).join(', ');
  }

  protected async send(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const result = await firstValueFrom(
        this.api.invite({ emails: this.emails(), fullName: this.fullName.trim() || null, role: this.role, branchIds: this.branchIds, message: this.message.trim() || null }),
      );
      this.toaster.show(
        result.sent.length
          ? `Invitación enviada a ${result.sent.length} persona(s).${result.skipped.length ? ' ' + result.skipped.join('; ') + '.' : ''}`
          : `No se envió ninguna invitación: ${result.skipped.join('; ')}.`,
        result.sent.length ? 'ok' : 'err',
      );
      this.saved.emit();
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}

/** Editar a un colaborador: rol, sucursales, responsable directo, cargo y equipos. */
@Component({
  selector: 'nx-member-dialog',
  imports: [Modal, Loading, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal [title]="member().fullName" [subtitle]="member().email" [wide]="true" (closed)="closed.emit()">
      @if (error(); as e) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
      }
      @if (options.value(); as opt) {
        <div class="form-grid">
          <div class="field">
            <label for="md1">Rol</label>
            <select id="md1" class="input" [(ngModel)]="role" [disabled]="member().isOwner || member().isMe">
              @for (r of opt.roles; track r.role) {
                @if (r.assignable || r.role === member().role) {
                  <option [value]="r.role">{{ r.name }}</option>
                }
              }
            </select>
            @if (member().isOwner || member().isMe) {
              <span class="small muted">{{ member().isOwner ? 'El rol del propietario no se cambia.' : 'No puedes cambiar tu propio rol.' }}</span>
            } @else if (role !== member().role) {
              <span class="small text-warn">Su sesión se cerrará para aplicar el nuevo rol.</span>
            }
          </div>
          <div class="field"><label for="md2">Cargo</label><input id="md2" class="input" [(ngModel)]="jobTitle" /></div>
          <div class="field">
            <label for="md3">Responsable directo</label>
            <select id="md3" class="input" [(ngModel)]="supervisorId">
              <option [ngValue]="null">Sin responsable</option>
              @for (p of opt.people; track p.id) {
                @if (p.id !== member().userId) {
                  <option [ngValue]="p.id">{{ p.name }}</option>
                }
              }
            </select>
          </div>
          <fieldset class="field col-span-full">
            <legend class="mb-1.5 text-[13px] font-medium">Sucursales</legend>
            <div class="flex flex-wrap gap-2">
              @for (b of opt.branches; track b.id) {
                <button class="chip" [class.on]="branchIds.includes(b.id)" [attr.aria-pressed]="branchIds.includes(b.id)" (click)="branchIds = toggle(branchIds, b.id)">{{ b.name }}</button>
              }
            </div>
          </fieldset>
          <fieldset class="field col-span-full">
            <legend class="mb-1.5 text-[13px] font-medium">Equipos de trabajo</legend>
            <div class="flex flex-wrap gap-2">
              @for (t of opt.teams; track t.id) {
                <button class="chip" [class.on]="teamIds.includes(t.id)" [attr.aria-pressed]="teamIds.includes(t.id)" (click)="teamIds = toggle(teamIds, t.id)">{{ t.name }}</button>
              } @empty {
                <span class="small muted">Aún no hay equipos de trabajo.</span>
              }
            </div>
          </fieldset>
        </div>
      } @else {
        <nx-loading />
      }
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button class="btn btn-primary" [disabled]="busy()" (click)="save()">Guardar</button>
      </ng-container>
    </nx-modal>
  `,
})
export class MemberDialog implements OnInit {
  private readonly api = inject(TeamApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly toggle = toggle;
  readonly member = input.required<Member>();
  readonly closed = output();
  readonly saved = output();
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected role: CompanyRole = 'ReadOnly';
  protected jobTitle = '';
  protected supervisorId: string | null = null;
  protected branchIds: string[] = [];
  protected teamIds: string[] = [];

  ngOnInit(): void {
    const m = this.member();
    this.role = m.role;
    this.jobTitle = m.jobTitle ?? '';
    this.supervisorId = m.supervisorId;
    this.branchIds = m.branches.map((b) => b.id);
    this.teamIds = m.teams.map((t) => t.id);
  }

  protected async save(): Promise<void> {
    const m = this.member();
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.assign(m.userId, { branchIds: this.branchIds, supervisorUserId: this.supervisorId, jobTitle: this.jobTitle.trim() || null, teamIds: this.teamIds }), { defaultValue: undefined });
      if (this.role !== m.role) await firstValueFrom(this.api.changeRole(m.userId, this.role), { defaultValue: undefined });
      this.toaster.show(`Datos de ${m.fullName} actualizados.`);
      this.saved.emit();
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}

/** Crear o editar un equipo de trabajo. */
@Component({
  selector: 'nx-team-dialog',
  imports: [Modal, Loading, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal [title]="team() ? 'Editar equipo' : 'Crear equipo de trabajo'" subtitle="Cada equipo pertenece a una sucursal y tiene un supervisor" (closed)="closed.emit()">
      @if (error(); as e) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
      }
      @if (options.value(); as opt) {
        <div class="form-grid">
          <div class="field col-span-full"><label for="tm1">Nombre <span class="req">*</span></label><input id="tm1" class="input" placeholder="Ej.: Instalaciones Daule" [(ngModel)]="name" /></div>
          <div class="field">
            <label for="tm2">Sucursal</label>
            <select id="tm2" class="input" [(ngModel)]="branchId">
              @for (b of opt.branches; track b.id) {
                <option [value]="b.id">{{ b.name }}</option>
              }
            </select>
          </div>
          <div class="field">
            <label for="tm3">Supervisor</label>
            <select id="tm3" class="input" [(ngModel)]="supervisorId">
              @for (p of opt.people; track p.id) {
                <option [value]="p.id">{{ p.name }}</option>
              }
            </select>
          </div>
          <fieldset class="field col-span-full">
            <legend class="mb-1.5 text-[13px] font-medium">Integrantes</legend>
            <div class="flex max-h-40 flex-wrap gap-2 overflow-y-auto">
              @for (p of opt.people; track p.id) {
                @if (p.id !== supervisorId) {
                  <button class="chip" [class.on]="memberIds.includes(p.id)" [attr.aria-pressed]="memberIds.includes(p.id)" (click)="memberIds = toggle(memberIds, p.id)">{{ p.name }}</button>
                }
              }
            </div>
          </fieldset>
        </div>
      } @else {
        <nx-loading />
      }
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button class="btn btn-primary" [disabled]="busy() || !name.trim() || !branchId || !supervisorId" (click)="save()">{{ team() ? 'Guardar' : 'Crear equipo' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class TeamDialog implements OnInit {
  private readonly api = inject(TeamApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly toggle = toggle;
  readonly team = input<WorkTeam | null>(null);
  readonly closed = output();
  readonly saved = output();
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected name = '';
  protected branchId = '';
  protected supervisorId = '';
  protected memberIds: string[] = [];

  ngOnInit(): void {
    const t = this.team();
    if (t) {
      this.name = t.name;
      this.branchId = t.branchId;
      this.supervisorId = t.supervisorId;
      this.memberIds = t.members.map((m) => m.id);
    } else {
      const sub = this.api.options().subscribe((o) => {
        this.branchId ||= o.branches[0]?.id ?? '';
        this.supervisorId ||= o.people[0]?.id ?? '';
        sub.unsubscribe();
      });
    }
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.saveTeam(this.team()?.id ?? null, { name: this.name.trim(), branchId: this.branchId, supervisorUserId: this.supervisorId, memberIds: this.memberIds.filter((m) => m !== this.supervisorId) }));
      this.toaster.show(this.team() ? 'Equipo actualizado.' : 'Equipo creado.');
      this.saved.emit();
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
