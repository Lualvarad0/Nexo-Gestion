import { ResponsiveTable } from '../../shared/responsive';
import { visitLabel } from './visit-label';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { VISIT_STATUS } from '../../shared/labels';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { LucideDynamicIcon } from '@lucide/angular';
import { VisitCreateDialog, VisitDetailDialog } from './visit-dialogs';
import type { Visit, VisitQuery } from '../../interfaces/visits';
import { VisitsApi } from '../../api/visits';

/** Tabla de visitas; al hacer clic en una fila se abre su detalle. */
@Component({
  selector: 'nx-visit-table',
  imports: [ResponsiveTable, StatusBadge, EmptyState, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (items().length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Visitas" class="data stack">
          <thead><tr><th data-rt="dato">Visita</th><th data-rt="secundario">Fecha y hora</th><th data-rt="titulo" data-rt-icon="receipt">Cliente</th><th data-rt="dato">Dirección</th><th data-rt="dato">Motivo</th><th data-rt="dato" data-rt-icon="user">Responsable</th><th data-rt="estado">Estado</th><th data-rt="accion">Próxima acción</th></tr></thead>
          <tbody>
            @for (v of items(); track v.id) {
              <tr data-rt-open class="cursor-pointer hover:bg-muted/50" (click)="open.emit(v.id)">
                <td data-label="Visita"><button class="mono font-semibold text-brand-hover hover:underline" (click)="$event.stopPropagation(); open.emit(v.id)">{{ v.code }}</button></td>
                <td data-label="Fecha" class="whitespace-nowrap">{{ v.date | date: 'dd/MM/yyyy' : 'UTC' }} {{ v.time.slice(0, 5) }}</td>
                <td data-label="Cliente">{{ v.customer }}</td>
                <td data-label="Dirección">{{ v.address }}<span class="sub">{{ v.city }}{{ v.province ? ', ' + v.province : '' }}</span></td>
                <td data-label="Motivo"><div>@if (v.visitType) { <b class="block">{{ visitLabel(v.visitType) }}</b> }{{ v.reason }}</div></td>
                <td data-label="Responsable">{{ v.assigned }}</td>
                <td data-label="Estado"><nx-status [look]="statuses[v.status]" /></td>
                <td data-label="Próxima acción">{{ v.nextAction ?? '—' }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card"><nx-empty [icon]="icons.pin" title="Sin visitas" text="No hay visitas en esta lista." /></div>
    }
  `,
})
export class VisitTable {
  protected readonly visitLabel = visitLabel;
  protected readonly icons = ICONS;
  protected readonly statuses = VISIT_STATUS;
  readonly items = input.required<Visit[]>();
  readonly open = output<string>();
}

interface ListPageData {
  title: string;
  subtitle: string;
  query: VisitQuery;
  /** Estados que se muestran (si se omite, todos los que devuelve la consulta). */
  statuses?: string[];
}

/** Visitas pendientes, realizadas y con próxima acción (cada ruta define su consulta). */
@Component({
  selector: 'nx-visit-list-page',
  imports: [PageHeader, Loading, LoadError, VisitTable, VisitDetailDialog, VisitCreateDialog, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header [title]="data.title" [subtitle]="data.subtitle" [icon]="icons.pin">
      @if (auth.can('Visits', 'Create')) {
        <button class="btn btn-primary" (click)="creating.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Asignar visita</button>
      }
    </nx-page-header>
    @if (visits.isLoading() && !visits.hasValue()) {
      <nx-loading />
    } @else if (visits.error()) {
      <nx-load-error message="No pudimos cargar las visitas." />
    } @else {
      <nx-visit-table [items]="rows()" (open)="open.set($event)" />
    }
    @if (open(); as id) {
      <nx-visit-detail-dialog [visitId]="id" (closed)="open.set(null)" (changed)="visits.reload()" />
    }
    @if (creating()) {
      <nx-visit-create-dialog (closed)="creating.set(false)" (saved)="creating.set(false); visits.reload()" />
    }
  `,
})
export class VisitListPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(VisitsApi);
  protected readonly icons = ICONS;
  protected readonly data = inject(ActivatedRoute).snapshot.data as ListPageData;
  protected readonly open = signal<string | null>(null);
  protected readonly creating = signal(false);
  protected readonly visits = rxResource({
    stream: () => this.api.list(this.data.query),
  });
  protected readonly rows = computed(() => {
    const all = this.visits.value() ?? [];
    return this.data.statuses ? all.filter((v) => this.data.statuses!.includes(v.status)) : all;
  });
}
