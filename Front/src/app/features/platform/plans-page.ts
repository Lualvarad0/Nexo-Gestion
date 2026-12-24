import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { PlatformApi } from '../../api/platform';
import { ICONS } from '../../shared/icons';
import { PlanStrip } from './plans/plan-strip';
import { COMPANY_STATUS } from '../../shared/labels';
import { LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';

@Component({
  selector: 'nx-platform-plans',
  imports: [DatePipe, FormsModule, LoadError, Loading, PageHeader, PlanStrip, RouterLink, StatusBadge],
  styleUrls: ['./platform.css', './platform-panels.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Planes" subtitle="Asignaciones de plan y antigüedad por empresa" [icon]="icons.grid" />
    @if (data.error()) {
      <nx-load-error message="No pudimos cargar las empresas."><button class="btn btn-secondary" (click)="data.reload()">Reintentar</button></nx-load-error>
    } @else if (data.hasValue()) {
      @if (billing.hasValue()) { <nx-plan-strip class="mb-4" [billing]="billing.value()" (changed)="billing.reload()" /> }
      <div class="plans-grid" aria-label="Planes disponibles">
        @for (plan of groups(); track plan.key) {
          <button type="button" class="pt-kpi plan-choice" [attr.aria-pressed]="selected() === plan.key" (click)="select(plan.key)">
            <strong class="plan-name">{{ plan.name }}</strong>
            <span class="plan-description">{{ plan.tagline }} · {{ '$' + plan.monthlyPrice }} al mes</span>
            <span class="plan-enrollment"><strong>{{ plan.total }}</strong> {{ plan.total === 1 ? 'empresa asignada' : 'empresas asignadas' }}</span>
          </button>
        }
      </div>
      <label class="field mb-4"><span>Buscar empresa por nombre o identificador</span>
        <input class="input" type="search" [ngModel]="query()" (ngModelChange)="query.set($event)" />
      </label>
      @for (plan of groups(); track plan.key) {
        @if (!selected() || selected() === plan.key) {
          <section class="pt-panel mb-4" [attr.aria-label]="'Empresas con plan ' + plan.name">
            <header class="card-hd"><h2>{{ plan.name }}</h2></header>
            <div class="card-bd plan-company-grid">
              @for (company of plan.companies; track company.id) {
                <article class="plan-company-card">
                  <header><strong>{{ company.name }}</strong><nx-status [look]="statuses[company.status]" /></header>
                  <small class="mono">{{ company.slug }}</small>
                  <dl>
                    <div><dt>Plan desde</dt><dd>{{ (company.planAssignedAt | date:'dd/MM/yyyy') ?? 'Sin registro' }}</dd></div>
                    <div><dt>Equipo activo</dt><dd>{{ company.users }}</dd></div>
                  </dl>
                  <a class="btn btn-sm btn-secondary" [routerLink]="['/plataforma/empresas', company.id]">Administrar<span class="sr-only"> {{ company.name }}</span></a>
                </article>
              } @empty { <p class="muted">No hay empresas para este plan con la búsqueda actual.</p> }
            </div>
          </section>
        }
      }
    } @else { <nx-loading /> }
  `,
  styles: [`
    .plans-grid, .plan-company-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 235px), 1fr)); gap: 12px; }
    .plans-grid { margin-bottom: 16px; }
    .plan-choice { display: flex; flex-direction: column; text-align: left; cursor: pointer; gap: 7px; }
    .plan-choice[aria-pressed="true"] { outline: 2px solid var(--tone-solid); outline-offset: -2px; }
    .plan-audience { font-size: 12px; font-weight: 600; }
    .plan-name { font-family: var(--font-display); font-size: 25px; }
    .plan-description { flex: 1; line-height: 1.45; }
    .plan-enrollment { padding-top: 10px; border-top: 1px solid var(--tone-border); }
    .plan-company-card { padding: 14px; border: 1px solid var(--color-line); border-radius: var(--radius-lg); overflow-wrap: anywhere; }
    .plan-company-card header { display: flex; justify-content: space-between; align-items: flex-start; gap: 8px; }
    .plan-company-card dl { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .plan-company-card dd { margin: 0; font-weight: 600; }
    .plan-company-card dt, .plan-company-card small { color: var(--color-ink-2); }
  `],
})
export class PlansPage {
  private readonly api = inject(PlatformApi);
  protected readonly data = rxResource({ stream: () => this.api.companies() });
  protected readonly billing = rxResource({ stream: () => this.api.billing() });
  protected readonly icons = ICONS;
  protected readonly statuses = COMPANY_STATUS;
  private readonly plans = toSignal(this.api.plans(), { initialValue: [] });
  protected readonly selected = signal<string | null>(null);
  protected readonly query = signal('');
  protected readonly groups = computed(() => {
    const query = this.query().trim().toLocaleLowerCase('es');
    const companies = (this.data.value() ?? []).filter(company => company.status !== 'Archived');
    return this.plans().map(plan => {
      const assigned = companies.filter(company => company.plan === plan.key);
      return { ...plan, total: assigned.length, companies: assigned.filter(company =>
        company.name.toLocaleLowerCase('es').includes(query) || company.slug.includes(query))
        .sort((a, b) => a.name.localeCompare(b.name, 'es', { sensitivity: 'base' })) };
    });
  });
  protected select(plan: string): void {
    this.selected.update(current => current === plan ? null : plan);
  }
}
