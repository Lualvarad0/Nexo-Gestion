import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { BUSINESS_ACTIVITIES } from '../../interfaces/platform/platform-contracts';
import { ICONS } from '../../shared/icons';
import { LoadError, Loading, PageHeader } from '../../shared/ui';
import { PlatformApi } from '../../api/platform';

@Component({
  selector: 'nx-system-control',
  imports: [LoadError, Loading, PageHeader, RouterLink],
  styleUrls: ['./platform.css', './platform-panels.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Control del sistema" subtitle="Empresas, acceso y supervisión de la plataforma" [icon]="icons.shield">
      <a class="btn btn-primary" routerLink="/plataforma/crear">Crear empresa</a>
      <a class="btn btn-secondary" routerLink="/plataforma/historial">Auditoría global</a>
    </nx-page-header>
    @if (data.error()) {
      <nx-load-error message="No pudimos cargar los controles."><button class="btn btn-secondary" (click)="data.reload()">Reintentar</button></nx-load-error>
    } @else if (data.hasValue()) {
      <div class="pt-kpis">
        @for (item of statusCounts(); track item.status) {
          <a class="pt-kpi" [attr.data-tone]="item.tone" routerLink="/plataforma/empresas" [queryParams]="{ estado: item.status }">
            <span class="lbl">{{ item.label }}</span><div class="val">{{ item.total }}</div>
            <span class="hint">Administrar empresas</span>
          </a>
        }
      </div>
      <div class="platform-workspace-grid">
        <section class="pt-panel">
          <header class="card-hd"><h2>Empresas por actividad</h2></header>
          <div class="card-bd">
            @for (item of activityCounts(); track item.activity) {
              <article class="platform-workspace">
                <div><strong>{{ item.label }}</strong><small>{{ item.total }} {{ item.total === 1 ? 'empresa' : 'empresas' }}</small></div>
                <a class="btn btn-sm btn-secondary" routerLink="/plataforma/empresas" [queryParams]="{ giro: item.activity }">Abrir directorio</a>
              </article>
            }
          </div>
        </section>
        <section class="pt-panel">
          <header class="card-hd"><h2>Accesos e invitaciones</h2></header>
          <div class="card-bd">
            <p>{{ openInvitations() }} invitaciones vigentes en empresas activas o pendientes.</p>
            <a class="btn btn-secondary" routerLink="/plataforma/invitaciones">Administrar invitaciones y cupos</a>
          </div>
        </section>
      </div>
    } @else { <nx-loading /> }
  `,
})
export class SystemControlPage {
  private readonly api = inject(PlatformApi);
  protected readonly icons = ICONS;
  protected readonly data = rxResource({ stream: () => this.api.companies() });
  protected readonly statusCounts = computed(() => [
    { status: 'Active', label: 'Activas', tone: 'green' },
    { status: 'Pending', label: 'Pendientes de activación', tone: 'amber' },
    { status: 'Suspended', label: 'Suspendidas', tone: 'red' },
    { status: 'Archived', label: 'Archivadas', tone: 'violet' },
  ].map(item => ({ ...item, total: (this.data.value() ?? []).filter(company => company.status === item.status).length })));
  protected readonly activityCounts = computed(() => [...Object.entries(BUSINESS_ACTIVITIES), ['Unspecified', 'Sin clasificar']]
    .map(([activity, label]) => ({ activity, label,
      total: (this.data.value() ?? []).filter(company => company.status !== 'Archived' && (company.activity ?? 'Unspecified') === activity).length,
    })));
  protected readonly openInvitations = computed(() => (this.data.value() ?? [])
    .filter(company => company.status === 'Active' || company.status === 'Pending')
    .reduce((total, company) => total + company.pendingInvitations, 0));
}
