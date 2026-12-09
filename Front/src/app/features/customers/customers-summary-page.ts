import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { MONTHS_SHORT } from '../../shared/labels';
import { Kpi, LoadError, Loading, PageHeader } from '../../shared/ui';
import { CustomersApi } from '../../api/customers';
import { FollowUpTable } from './follow-ups-page';

@Component({
  selector: 'nx-customers-summary-page',
  imports: [PageHeader, Kpi, Loading, LoadError, FollowUpTable, FormsModule, RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Resumen de clientes" subtitle="Cartera, segmentos y seguimientos comerciales" [icon]="icons.users">
      <a class="btn btn-primary" routerLink="/app/clientes/directorio"><svg [lucideIcon]="icons.list" aria-hidden="true"></svg>Ver directorio</a>
    </nx-page-header>
    <div class="filters">
      <div class="field">
        <label for="sr">Relación comercial</label>
        <select id="sr" class="input" [ngModel]="relationship()" (ngModelChange)="relationship.set($event)">
          <option value="">Todas</option>
          @for (r of relationships.value(); track r) {
            <option [value]="r">{{ r }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="sp">Tipo de persona</label>
        <select id="sp" class="input" [ngModel]="personType()" (ngModelChange)="personType.set($event)">
          <option value="">Todos</option>
          <option value="Natural">Natural</option>
          <option value="Legal">Jurídica</option>
        </select>
      </div>
    </div>
    @if (summary.isLoading() && !summary.hasValue()) {
      <nx-loading />
    } @else if (summary.error()) {
      <nx-load-error message="No pudimos cargar el resumen." />
    } @else if (summary.value(); as s) {
      <div class="mb-4 grid grid-cols-4 gap-4 max-xl:grid-cols-2">
        <a class="kpi" routerLink="/app/clientes/directorio"><nx-kpi label="Clientes" [value]="s.total" [icon]="icons.users" [hint]="s.legal + ' jurídicas · ' + s.natural + ' naturales'" /></a>
        <div class="kpi"><nx-kpi label="Nuevos" [value]="s.new" [icon]="icons.plus" hint="Segmento nuevo" /></div>
        <div class="kpi"><nx-kpi label="Inactivos" [value]="s.inactive" [icon]="icons.clock" hint="Para recuperar" /></div>
        <a class="kpi" routerLink="/app/clientes/seguimientos"><nx-kpi label="Seguimientos pendientes" [value]="s.pendingFollowUps.length" [icon]="icons.clipboard" hint="Ver seguimientos" /></a>
      </div>
      <div class="mb-4 grid grid-cols-2 gap-4 max-lg:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Clientes por relación comercial</h3></div>
          <div class="card-bd">
            @for (v of s.byRelationship; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,160px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="(v.value / maxRel()) * 100"></i></div><b class="num">{{ v.value }}</b>
              </div>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Clientes nuevos por mes</h3></div>
          <div class="card-bd">
            <div class="flex h-40 items-end gap-3" role="img" aria-label="Clientes nuevos de los últimos 6 meses">
              @for (m of s.newPerMonth; track m.name) {
                <div class="flex flex-1 flex-col items-center gap-1">
                  <span class="small">{{ m.value }}</span>
                  <div class="w-1/2 rounded-t bg-ok" [style.height.px]="(m.value / maxNew()) * 110 + 2"></div>
                  <span class="small muted">{{ monthLabel(m.name) }}</span>
                </div>
              }
            </div>
          </div>
        </section>
      </div>
      <section class="card">
        <div class="card-hd"><h3>Seguimientos pendientes</h3></div>
        <nx-follow-up-table [items]="s.pendingFollowUps" />
        <a class="card-more" routerLink="/app/clientes/seguimientos">Ver más<svg [lucideIcon]="icons.chevronRight" aria-hidden="true"></svg></a>
      </section>
    }
  `,
})
export class CustomersSummaryPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(CustomersApi);
  protected readonly icons = ICONS;
  protected readonly relationship = signal('');
  protected readonly personType = signal('');
  protected readonly relationships = rxResource({ stream: () => this.api.relationships() });
  protected readonly summary = rxResource({
    params: () => ({ r: this.relationship(), p: this.personType() }),
    stream: ({ params }) => this.api.summary(params.r || undefined, params.p || undefined),
  });
  protected readonly maxRel = computed(() => Math.max(1, ...(this.summary.value()?.byRelationship.map((v) => v.value) ?? [1])));
  protected readonly maxNew = computed(() => Math.max(1, ...(this.summary.value()?.newPerMonth.map((v) => v.value) ?? [1])));

  protected monthLabel(key: string): string {
    return MONTHS_SHORT[Number(key.split('-')[1]) - 1];
  }
}
