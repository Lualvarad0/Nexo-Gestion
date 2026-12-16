import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { MONTHS_SHORT, VISIT_STATUS } from '../../shared/labels';
import { Kpi, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { VisitCreateDialog, VisitDetailDialog } from './visit-dialogs';
import { VisitsApi } from '../../api/visits';

@Component({
  selector: 'nx-visits-summary-page',
  imports: [ResponsiveTable, MobileFilters, PageHeader, Kpi, Loading, LoadError, StatusBadge, VisitDetailDialog, VisitCreateDialog, FormsModule, RouterLink, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Resumen de visitas" subtitle="Pendientes, realizadas y fuera de la ciudad principal" [icon]="icons.pin">
      <a class="btn btn-secondary" routerLink="/app/visitas/mi-dia"><svg [lucideIcon]="icons.phone" aria-hidden="true"></svg>Mis visitas</a>
      @if (auth.can('Visits', 'Create')) {
        <button class="btn btn-primary" (click)="creating.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Asignar visita</button>
      }
    </nx-page-header>
    <div nxMobileFilters class="filters">
      <div class="field">
        <label for="vs1">Responsable</label>
        <select id="vs1" class="input" [ngModel]="person()" (ngModelChange)="person.set($event)">
          <option value="">Todos</option>
          @for (p of people(); track p.id) {
            <option [value]="p.id">{{ p.name }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="vs2">Provincia</label>
        <select id="vs2" class="input" [ngModel]="province()" (ngModelChange)="province.set($event)">
          <option value="">Todas</option>
          @for (p of provinces(); track p) {
            <option [value]="p">{{ p }}</option>
          }
        </select>
      </div>
    </div>
    @if (summary.isLoading() && !summary.hasValue()) {
      <nx-loading />
    } @else if (summary.error()) {
      <nx-load-error message="No pudimos cargar el resumen de visitas." />
    } @else if (summary.value(); as s) {
      <div class="mb-4 grid grid-cols-4 gap-4 max-xl:grid-cols-2">
        <a class="kpi" routerLink="/app/visitas/pendientes"><nx-kpi label="Pendientes" [value]="s.open" [icon]="icons.clock" hint="Por realizar" /></a>
        <a class="kpi" routerLink="/app/visitas/realizadas"><nx-kpi label="Realizadas" [value]="s.done" [icon]="icons.ok" hint="Con resultado registrado" /></a>
        <a class="kpi" routerLink="/app/visitas/agenda"><nx-kpi label="Reprogramadas o canceladas" [value]="s.rescheduledOrCancelled" [icon]="icons.calendar" hint="Ver agenda" /></a>
        <div class="kpi"><nx-kpi [label]="'Fuera de ' + (s.mainCity ?? 'la ciudad principal')" [value]="s.outsideMainCity" [icon]="icons.truck" [hint]="s.outsideCities.join(', ') || 'Ninguna'" /></div>
      </div>
      <div class="mb-4 grid grid-cols-3 gap-4 max-xl:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Visitas por estado</h3></div>
          <div class="card-bd">
            @for (v of s.byStatus; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,120px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ statuses[v.name].label }}</span><div class="bar"><i [style.width.%]="(v.value / max(s.byStatus)) * 100"></i></div><b class="num">{{ v.value }}</b>
              </div>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Visitas por responsable</h3></div>
          <div class="card-bd">
            @for (v of s.byPerson; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,140px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="(v.value / max(s.byPerson)) * 100"></i></div><b class="num">{{ v.value }}</b>
              </div>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Visitas por mes</h3></div>
          <div class="card-bd">
            <div class="flex h-40 items-end gap-3" role="img" aria-label="Visitas de los últimos 6 meses">
              @for (m of s.byMonth; track m.name) {
                <div class="flex flex-1 flex-col items-center gap-1">
                  <span class="small">{{ m.value }}</span>
                  <div class="w-1/2 rounded-t bg-brand" [style.height.px]="(m.value / max(s.byMonth)) * 110 + 2"></div>
                  <span class="small muted">{{ monthLabel(m.name) }}</span>
                </div>
              }
            </div>
          </div>
        </section>
      </div>
      <div class="grid grid-cols-2 gap-4 max-lg:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Próximas visitas</h3><span class="end"><a class="btn btn-sm btn-ghost" routerLink="/app/visitas/agenda">Ver agenda</a></span></div>
          <div class="table-wrap border-0">
            <table nxResponsiveTable="Próximas visitas" class="data">
              <tbody>
                @for (v of s.upcoming; track v.id) {
                  <tr data-rt-open class="cursor-pointer hover:bg-muted/50" (click)="open.set(v.id)">
                    <td data-rt="secundario" class="whitespace-nowrap">{{ v.date | date: 'dd/MM' : 'UTC' }} {{ v.time.slice(0, 5) }}</td>
                    <td data-rt="titulo" data-rt-icon="receipt">{{ v.customer }}<span class="sub">{{ v.reason }}</span></td>
                    <td data-rt="dato" data-rt-icon="clock">{{ v.assigned }}</td>
                    <td data-rt="estado"><nx-status [look]="statuses[v.status]" /></td>
                  </tr>
                } @empty {
                  <tr><td class="muted">Sin visitas próximas.</td></tr>
                }
              </tbody>
            </table>
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Visitas por provincia</h3></div>
          <div class="card-bd">
            @for (v of s.byProvince; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,140px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name || 'Sin provincia' }}</span><div class="bar"><i [style.width.%]="(v.value / max(s.byProvince)) * 100"></i></div><b class="num">{{ v.value }}</b>
              </div>
            }
          </div>
        </section>
      </div>
    }
    @if (open(); as id) {
      <nx-visit-detail-dialog [visitId]="id" (closed)="open.set(null)" (changed)="summary.reload()" />
    }
    @if (creating()) {
      <nx-visit-create-dialog (closed)="creating.set(false)" (saved)="creating.set(false); summary.reload()" />
    }
  `,
})
export class VisitsSummaryPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(VisitsApi);
  protected readonly icons = ICONS;
  protected readonly statuses = VISIT_STATUS;
  protected readonly person = signal('');
  protected readonly province = signal('');
  protected readonly open = signal<string | null>(null);
  protected readonly creating = signal(false);
  protected readonly summary = rxResource({
    params: () => ({ p: this.person(), v: this.province() }),
    stream: ({ params }) => this.api.summary(params.p || undefined, params.v || undefined),
  });
  private readonly all = rxResource({ stream: () => this.api.list({}) });
  protected readonly people = computed(() => {
    const seen = new Map<string, string>();
    for (const v of this.all.value() ?? []) seen.set(v.assignedUserId, v.assigned);
    return [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
  });
  protected readonly provinces = computed(() => [...new Set((this.all.value() ?? []).map((v) => v.province).filter(Boolean))].sort());

  protected max(list: { value: number }[]): number {
    return Math.max(1, ...list.map((x) => x.value));
  }

  protected monthLabel(key: string): string {
    return MONTHS_SHORT[Number(key.split('-')[1]) - 1];
  }
}
