import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { COMPANY_STATUS } from '../../shared/labels';
import { ICONS } from '../../shared/icons';
import { LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { BUSINESS_ACTIVITIES } from '../../interfaces/platform/platform-contracts';
import { AuditPage } from './audit-page';
import { CompaniesPage } from './companies-page';
import { InvitationsPage } from './invitations-page';
import { PlatformTeamPage } from './platform-team-page';
import { PlatformApi } from '../../api/platform';

@Component({
  selector: 'nx-platform-company',
  imports: [AuditPage, CompaniesPage, InvitationsPage, LoadError, Loading, PageHeader, PlatformTeamPage, RouterLink, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="btn btn-ghost btn-sm mb-2" routerLink="/plataforma/empresas">← Empresas</a>
    @if (data.value(); as workspace) {
      <nx-page-header [title]="workspace.name" [subtitle]="workspace.activity ? activities[workspace.activity] : 'Actividad sin clasificar'" [icon]="icons.building">
        <nx-status [look]="status[workspace.status]" />
      </nx-page-header>
      <nav aria-label="Administración de la empresa" class="company-tabs">
        @for (item of tabs; track item.path) {
          <a class="btn btn-sm" [class.btn-secondary]="tab() === item.path" [attr.aria-current]="tab() === item.path ? 'page' : null"
            [routerLink]="item.path ? ['/plataforma/empresas', company(), item.path] : ['/plataforma/empresas', company()]">{{ item.label }}</a>
        }
      </nav>
      @switch (tab()) {
        @case ('equipo') { <nx-platform-team [company]="company()" [embedded]="true" /> }
        @case ('invitaciones') { <nx-invitations-page [empresa]="company()" [embedded]="true" /> }
        @case ('historial') { <nx-audit-page [empresa]="company()" [nombre]="workspace.name" [embedded]="true" /> }
        @default { <nx-companies-page [companyScope]="company()" (changed)="data.reload()" /> }
      }
    } @else if (data.error()) {
      <nx-load-error message="No pudimos cargar esta empresa."><button class="btn btn-secondary" (click)="data.reload()">Reintentar</button></nx-load-error>
    } @else { <nx-loading /> }
  `,
  styles: ['.company-tabs { display:flex; flex-wrap:wrap; gap:6px; padding-bottom:12px; margin-bottom:16px; border-bottom:1px solid var(--color-line); }'],
})
export class PlatformCompanyPage {
  private readonly api = inject(PlatformApi);
  readonly company = input.required<string>();
  readonly tab = input('');
  protected readonly data = rxResource({ params: this.company, stream: ({ params }) => this.api.company(params) });
  protected readonly icons = ICONS;
  protected readonly activities = BUSINESS_ACTIVITIES;
  protected readonly status = COMPANY_STATUS;
  protected readonly tabs = [
    { path: '', label: 'Datos y acceso' },
    { path: 'equipo', label: 'Equipo y módulos' },
    { path: 'invitaciones', label: 'Invitaciones y cupos' },
    { path: 'historial', label: 'Historial de empresa' },
  ];
}
