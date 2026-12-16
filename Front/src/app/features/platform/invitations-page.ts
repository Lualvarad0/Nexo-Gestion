import { injectMobileList } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom, map } from 'rxjs';
import { ApiError } from '../../api/core';
import type { CompanyItem } from '../../interfaces/platform';
import { BUSINESS_ACTIVITIES } from '../../interfaces/platform/platform-contracts';
import { CompanyLogo } from '../../layout/shared/brand';
import { ICONS } from '../../shared/icons';
import { COMPANY_STATUS, INVITATION_STATE, PLAN_LABEL } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { EmailHint, EmailVerification } from './email-check';
import { Pager, pageOf } from './pager';
import { PlatformApi } from '../../api/platform';

type InvitationFilter = CompanyItem['invitation'] | '';

@Component({
  selector: 'nx-invitations-page',
  imports: [PageHeader, StatusBadge, Loading, LoadError, EmptyState, Modal, FormsModule, RouterLink, LucideDynamicIcon, DatePipe, CompanyLogo, EmailHint, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./platform.css', './platform-panels.css'],
  template: `
    @if (!embedded()) { <nx-page-header title="Invitaciones por empresa" subtitle="Propietarios, colaboradores y cupos de cada espacio" [icon]="icons.mail" /> }
    @if (companies.error()) {
      <nx-load-error message="No pudimos cargar las invitaciones."><button class="btn btn-sm btn-secondary" (click)="companies.reload()">Reintentar</button></nx-load-error>
    } @else {
      <div class="grid min-w-0 items-start gap-4">
        @if (!embedded()) {
        <section class="pt-card" aria-label="Invitaciones">
          <div class="pt-tools">
            <label class="pt-search">
              <span class="sr-only">Buscar invitaciones</span>
              <svg [lucideIcon]="icons.search" aria-hidden="true"></svg>
              <input class="input" type="search" placeholder="Buscar empresa o correo" [ngModel]="search()" (ngModelChange)="search.set($event)" />
            </label>
            <div class="chips" role="group" aria-label="Estado de la invitación">
              @for (c of chips; track c.value) {
                <button class="chip" [class.on]="state() === c.value" [attr.aria-pressed]="state() === c.value" (click)="state.set(c.value)">
                  {{ c.label }}
                  @if (c.value && counts()[c.value]) {
                    <span class="muted">{{ counts()[c.value] }}</span>
                  }
                </button>
              }
            </div>
            <span class="pt-count">{{ filtered().length }} {{ filtered().length === 1 ? 'registro' : 'registros' }}</span>
          </div>
          @if (companies.isLoading() && !companies.hasValue()) {
            <nx-loading />
          } @else if (filtered().length) {
            <ul class="invitation-list">
              @for (c of visible(); track c.id) {
                <li>
                  <button type="button" class="invitation-card" [attr.aria-pressed]="c.id === selected()?.id" (click)="selectCompany(c.id)">
                    <span class="invitation-company-heading">
                      <nx-company-logo [initials]="initials(c.name)" />
                      <span><strong>{{ c.name }}</strong><small>{{ c.activity ? activities[c.activity] : 'Actividad sin clasificar' }}</small></span>
                    </span>
                    <span class="invitation-company-account">
                      <span><small>Plan</small><strong>{{ plans[c.plan] }}</strong></span>
                      <span><small>Equipo activo</small><strong>{{ c.users }} / {{ c.userLimit ?? 'Sin límite' }}</strong></span>
                    </span>
                    <span class="invitation-company-footer">
                      <small>Invitación del propietario</small><nx-status [look]="invitation[c.invitation]" />
                    </span>
                  </button>
                </li>
              }
            </ul>
            @if (filtered().length > pageSize) {
              <nx-pager [total]="filtered().length" [size]="pageSize" [(page)]="page" />
            }
          } @else {
            <nx-empty [icon]="icons.search" title="Sin invitaciones" text="No hay invitaciones que coincidan con la búsqueda." />
          }
        </section>
        }

        @if (selected(); as c) {
          <section id="company-invitation-detail" class="pt-panel" aria-label="Detalle de la invitación" tabindex="-1">
            <div class="card-hd invitation-detail-heading">
              <nx-company-logo [initials]="initials(c.name)" />
              <div class="min-w-0">
                <h3>{{ c.name }}</h3>
                <span class="small muted">{{ c.legalName }} · {{ c.country }}</span>
              </div>
              <nx-status class="end" [look]="status[c.status]" />
            </div>
            <dl class="invitation-company-profile">
              <div><dt>Actividad</dt><dd>{{ c.activity ? activities[c.activity] : 'Sin clasificar' }}</dd></div>
              <div><dt>Plan contratado</dt><dd>{{ plans[c.plan] }}</dd></div>
              <div><dt>Identificador</dt><dd class="mono">{{ c.slug }}</dd></div>
              <div><dt>Responsable</dt><dd>{{ c.ownerName }}<small>{{ c.ownerEmail }}</small></dd></div>
            </dl>
            <div class="card-bd invitation-workspace">
              <section class="invitation-history-card" aria-label="Personas que invitaron">
                <h4>Personas que invitaron</h4>
                @if (history.isLoading()) { <nx-loading /> }
                @else if (history.error()) {
                  <nx-load-error message="No pudimos cargar quién envió las invitaciones.">
                    <button class="btn btn-sm btn-secondary" (click)="history.reload()">Reintentar</button>
                  </nx-load-error>
                } @else {
                  <p class="small muted">Los reenvíos cuentan como envíos adicionales. Cada correo cuenta una vez por remitente.</p>
                  @for (inviter of history.value(); track inviter.inviterId) {
                    <details class="inviter-panel">
                      <summary>
                        <strong>{{ inviter.inviterName }}</strong>
                        <small>{{ inviter.peopleCount }} {{ inviter.peopleCount === 1 ? 'persona invitada' : 'personas invitadas' }} · {{ inviter.invitations.length }} {{ inviter.invitations.length === 1 ? 'envío' : 'envíos' }}</small>
                      </summary>
                      <ul class="inviter-rows">
                        @for (entry of inviter.invitations; track entry.id) {
                          <li><div><strong>{{ entry.fullName || entry.email }}</strong><small>{{ entry.email }} · {{ entry.kind === 'Owner' ? 'Propietario' : entry.role }}</small>
                            <small>Enviada el {{ entry.sentAt | date: 'dd/MM/yyyy HH:mm' }}</small></div>
                            <nx-status [look]="invitation[entry.status]" />
                          </li>
                        }
                      </ul>
                    </details>
                  } @empty { <p class="muted">Esta empresa todavía no tiene invitaciones registradas.</p> }
                }
              </section>
              <div>
              <section class="invitation-quota" aria-label="Cupo de la empresa">
                <h4>Cupo de personas</h4>
                <div class="quota-stats">
                  <div><strong>{{ c.users }}</strong><small>Personas activas</small></div>
                  <div><strong>{{ c.pendingInvitations }}</strong><small>Invitaciones vigentes</small></div>
                  <div><strong>{{ remaining(c) ?? '∞' }}</strong><small>Cupos disponibles</small></div>
                </div>
                @if (remaining(c); as slots) {
                  @if (slots <= 2) { <p class="small muted">Quedan pocos cupos para invitar.</p> }
                } @else if (remaining(c) === 0) {
                  <p class="small text-err">La empresa alcanzó su límite de invitaciones.</p>
                }
                <label class="field"><span>Límite de personas</span>
                  <input class="input" type="number" min="1" max="100000" step="1" placeholder="Cupo del plan"
                    [ngModel]="quotaLimit()" (ngModelChange)="quotaLimit.set($event)" />
                </label>
                <p class="small muted">Incluye las personas activas y las invitaciones vigentes. Deja el campo vacío para recuperar el cupo del plan.</p>
                @if (quotaError()) { <p class="small text-err" role="alert">{{ quotaError() }}</p> }
                <button type="button" class="btn btn-sm btn-secondary" [disabled]="quotaBusy() || quotaLimit() === (c.userLimit ?? null)" (click)="saveQuota(c)">Guardar límite</button>
                <a class="btn btn-sm btn-ghost" [routerLink]="['/plataforma/empresas', c.id, 'equipo']">Ver equipo</a>
              </section>
              <h4>Invitación del propietario</h4>
              <dl class="dl">
                <dt>Invitación</dt>
                <dd><nx-status [look]="invitation[c.invitation]" /></dd>
                <dt>Espacio</dt>
                <dd><nx-status [look]="status[c.status]" /></dd>
                <dt>Creado</dt>
                <dd>{{ c.createdAt | date: 'dd/MM/yyyy' }}</dd>
                @if (c.invitationSentAt) {
                  <dt>Enviada</dt>
                  <dd>{{ c.invitationSentAt | date: 'dd/MM/yyyy HH:mm' }}</dd>
                  <dt>Vence</dt>
                  <dd>{{ c.invitationExpiresAt | date: 'dd/MM/yyyy HH:mm' }}</dd>
                }
              </dl>
              <hr class="my-4 border-line" />
              @if (c.invitation === 'Accepted') {
                <div class="alert alert-ok mb-0">
                  <svg [lucideIcon]="icons.ok" aria-hidden="true"></svg>
                  <div>{{ c.ownerName }} ya aceptó la invitación y administra el espacio.</div>
                </div>
              } @else {
                <div class="field mb-3">
                  <label for="n">Nombre del propietario</label>
                  <input id="n" class="input" [ngModel]="form().name" (ngModelChange)="setForm('name', $event)" />
                </div>
                <div class="field">
                  <label for="m">Correo del propietario</label>
                  <input id="m" class="input" type="email" autocomplete="off" aria-describedby="m-hint"
                    [ngModel]="form().email" (ngModelChange)="setForm('email', $event)" (blur)="emailCheck.check(form().email)"
                    [attr.aria-invalid]="emailCheck.state().kind === 'error'" />
                  <nx-email-hint errorId="m-hint" [state]="emailCheck.state()" [accept]="useSuggestion" />
                </div>
                <p class="small muted">Se invalidará cualquier enlace anterior y el nuevo vencerá en 7 días.</p>
                @if (error(); as e) {
                  <span class="field-error mb-2"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg>{{ e }}</span>
                }
                <button class="btn btn-primary mb-2 w-full" [disabled]="busy() || c.status === 'Archived' || (remaining(c) === 0 && c.invitation !== 'Pending')" (click)="send(c)">
                  <svg [lucideIcon]="busy() ? icons.loader : icons.send" [class.animate-spin]="busy()" aria-hidden="true"></svg>
                  {{ c.invitation === 'NotSent' ? 'Enviar invitación' : 'Reenviar invitación' }}
                </button>
                @if (c.invitation === 'Pending' || c.invitation === 'Expired') {
                  <button class="btn btn-secondary w-full text-err!" (click)="confirmRevoke.set(true)">
                    <svg [lucideIcon]="icons.close" aria-hidden="true"></svg>Revocar invitación
                  </button>
                }
              }
              </div>
            </div>
          </section>
          @if (confirmRevoke()) {
            <nx-modal title="Revocar invitación" (closed)="confirmRevoke.set(false)">
              <p class="m-0">El enlace enviado a <b>{{ c.ownerEmail }}</b> dejará de funcionar. El espacio seguirá pendiente hasta enviar una nueva invitación.</p>
              <ng-container footer>
                <button class="btn btn-secondary" (click)="confirmRevoke.set(false)">Cancelar</button>
                <button class="btn btn-danger" [disabled]="busy()" (click)="revoke(c)">Revocar invitación</button>
              </ng-container>
            </nx-modal>
          }
        }
      </div>
    }
  `,
})
export class InvitationsPage {
  private readonly api = inject(PlatformApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly invitation = INVITATION_STATE;
  protected readonly status = COMPANY_STATUS;
  protected readonly plans = PLAN_LABEL;
  protected readonly activities = BUSINESS_ACTIVITIES;
  protected readonly chips: { value: InvitationFilter; label: string }[] = [
    { value: '', label: 'Todas' },
    { value: 'Pending', label: 'Pendientes' },
    { value: 'Expired', label: 'Vencidas' },
    { value: 'Accepted', label: 'Aceptadas' },
  ];

  readonly empresa = input<string>();
  readonly embedded = input(false);
  readonly changed = output();
  protected readonly companies = rxResource({ params: () => ({ id: this.embedded() ? this.empresa() : undefined }),
    stream: ({ params }) => params.id ? this.api.company(params.id).pipe(map(company => [company])) : this.api.companies() });
  protected readonly search = signal('');
  protected readonly state = signal<InvitationFilter>('');
  protected readonly counts = computed(() => {
    const counts: Record<string, number> = {};
    for (const c of this.companies.value() ?? []) counts[c.invitation] = (counts[c.invitation] ?? 0) + 1;
    return counts;
  });
  protected readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    const state = this.state();
    return (this.companies.value() ?? []).filter(
      (c) => (!state || c.invitation === state) && (!q || [c.name, c.slug, c.ownerName, c.ownerEmail].some((v) => v.toLowerCase().includes(q))),
    );
  });
  protected readonly pageSize = 10;
  protected readonly page = linkedSignal({ source: () => [this.search(), this.state()], computation: () => 0 });
  private readonly mobile = injectMobileList();
  protected readonly visible = computed(() => pageOf(this.filtered(), this.page(), this.pageSize, this.mobile()));

  protected readonly selectedId = linkedSignal(() => this.empresa() ?? null);
  protected readonly selected = computed<CompanyItem | null>(() => {
    const list = this.companies.value() ?? [];
    return list.find((c) => c.id === this.selectedId()) ?? list.find((c) => c.invitation !== 'Accepted') ?? list[0] ?? null;
  });
  protected readonly history = rxResource({ params: () => this.selected()?.id, stream: ({ params }) => this.api.companyInvitations(params) });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly confirmRevoke = signal(false);

  protected selectCompany(id: string): void {
    this.selectedId.set(id);
    requestAnimationFrame(() => document.getElementById('company-invitation-detail')?.focus());
  }
  protected readonly quotaLimit = linkedSignal(() => this.selected()?.userLimit ?? null);
  protected readonly quotaBusy = signal(false);
  protected readonly quotaError = linkedSignal({ source: () => this.selected()?.id, computation: () => '' });
  /** Formulario que se reinicia al elegir otra empresa. */
  protected readonly form = linkedSignal(() => ({ name: this.selected()?.ownerName ?? '', email: this.selected()?.ownerEmail ?? '' }));
  protected readonly emailCheck = new EmailVerification(this.api);
  protected readonly useSuggestion = (email: string) => {
    this.setForm('email', email);
    void this.emailCheck.check(email);
  };

  protected initials(name: string): string {
    return name
      .split(/\s+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((w) => w[0])
      .join('')
      .toUpperCase();
  }

  protected setForm(field: 'name' | 'email', value: string): void {
    if (field === 'email') this.emailCheck.reset();
    this.form.update((f) => ({ ...f, [field]: value }));
  }

  protected remaining(company: CompanyItem): number | null {
    return company.userLimit == null ? null : Math.max(0, company.userLimit - company.users - company.pendingInvitations);
  }

  protected async saveQuota(company: CompanyItem): Promise<void> {
    const limit = this.quotaLimit();
    this.quotaError.set('');
    if (limit !== null && (!Number.isInteger(limit) || limit < Math.max(1, company.users + company.pendingInvitations) || limit > 100000)) {
      this.quotaError.set('El límite debe ser un entero entre 1 y 100 000 y cubrir los cupos ya ocupados.');
      return;
    }
    this.quotaBusy.set(true);
    try {
      await firstValueFrom(this.api.setInvitationQuota(company.id, limit));
      this.toaster.show('Límite de la empresa actualizado.');
      this.companies.reload();
      this.changed.emit();
    } catch (e) {
      if (this.selected()?.id === company.id) this.quotaError.set((e as ApiError).message);
    } finally {
      this.quotaBusy.set(false);
    }
  }

  protected async send(company: CompanyItem): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    try {
      if (!(await this.emailCheck.check(this.form().email))) return;
      await firstValueFrom(this.api.sendInvitation(company.id, { fullName: this.form().name, email: this.form().email, role: 'CompanyOwner', message: null }));
      this.history.reload();
      this.toaster.show(`Invitación enviada a ${this.form().email}.`);
      this.companies.reload();
      this.changed.emit();
    } catch (e) {
      const error = e as ApiError;
      this.error.set([error.message, ...Object.values(error.errors ?? {}).flat()].join(' '));
    } finally {
      this.busy.set(false);
    }
  }

  protected async revoke(company: CompanyItem): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.revokeInvitation(company.id));
      this.history.reload();
      this.confirmRevoke.set(false);
      this.toaster.show('Invitación revocada.');
      this.companies.reload();
      this.changed.emit();
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
