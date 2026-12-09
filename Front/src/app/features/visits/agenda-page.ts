import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { VISIT_STATUS } from '../../shared/labels';
import { LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { VisitCreateDialog, VisitDetailDialog, isoDay } from './visit-dialogs';
import { VisitTable } from './visit-table';
import type { Visit, VisitStatus } from '../../interfaces/visits';
import { VisitsApi } from '../../api/visits';

const DAY_NAMES = ['Dom', 'Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb'];

function monday(d: Date): Date {
  const r = new Date(d.getFullYear(), d.getMonth(), d.getDate());
  r.setDate(r.getDate() - ((r.getDay() + 6) % 7));
  return r;
}

@Component({
  selector: 'nx-visits-agenda-page',
  imports: [PageHeader, Loading, LoadError, StatusBadge, VisitTable, VisitDetailDialog, VisitCreateDialog, FormsModule, RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Agenda de visitas" subtitle="Visitas a clientes del personal técnico y de campo" [icon]="icons.pin">
      <a class="btn btn-secondary" routerLink="/app/visitas/mi-dia"><svg [lucideIcon]="icons.phone" aria-hidden="true"></svg>Mis visitas</a>
      @if (auth.can('Visits', 'Create')) {
        <button class="btn btn-primary" (click)="create.set(today)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Asignar visita</button>
      }
    </nx-page-header>
    <div class="filters">
      <div class="field">
        <span class="mb-1 block text-[13px] font-medium">Vista</span>
        <div class="flex gap-2" role="group" aria-label="Vista">
          <button class="chip" [class.on]="mode() === 'week'" [attr.aria-pressed]="mode() === 'week'" (click)="mode.set('week')"><svg [lucideIcon]="icons.calendar" aria-hidden="true"></svg>Semana</button>
          <button class="chip" [class.on]="mode() === 'list'" [attr.aria-pressed]="mode() === 'list'" (click)="mode.set('list')"><svg [lucideIcon]="icons.list" aria-hidden="true"></svg>Lista</button>
        </div>
      </div>
      <div class="field">
        <label for="ag1">Responsable</label>
        <select id="ag1" class="input" [ngModel]="person()" (ngModelChange)="person.set($event)">
          <option value="">Todos</option>
          @for (p of people(); track p.id) {
            <option [value]="p.id">{{ p.name }}</option>
          }
        </select>
      </div>
      <div class="field">
        <span class="mb-1 block text-[13px] font-medium">Estado</span>
        <div class="flex flex-wrap gap-2" role="group" aria-label="Estado">
          <button class="chip" [class.on]="status() === ''" (click)="status.set('')">Todos</button>
          @for (s of statusKeys; track s) {
            <button class="chip" [class.on]="status() === s" [attr.aria-pressed]="status() === s" (click)="status.set(s)">{{ statuses[s].label }}</button>
          }
        </div>
      </div>
    </div>
    @if (visits.isLoading() && !visits.hasValue()) {
      <nx-loading />
    } @else if (visits.error()) {
      <nx-load-error message="No pudimos cargar la agenda." />
    } @else if (mode() === 'week') {
      <div class="mb-3 flex items-center gap-2">
        <button class="btn btn-sm btn-secondary" (click)="shift(-7)" aria-label="Semana anterior"><svg [lucideIcon]="icons.back" aria-hidden="true"></svg></button>
        <b class="text-[15px]">Semana del {{ days()[0].label }} al {{ days()[5].label }}</b>
        <button class="btn btn-sm btn-secondary" (click)="shift(7)" aria-label="Semana siguiente"><svg [lucideIcon]="icons.back" class="rotate-180" aria-hidden="true"></svg></button>
        <button class="btn btn-sm btn-ghost" (click)="weekStart.set(monday(now))">Hoy</button>
      </div>
      <div class="card overflow-x-auto">
        <div class="grid min-w-[900px] grid-cols-6">
          @for (d of days(); track d.iso) {
            <div class="border-r border-line last:border-r-0">
              <div class="border-b border-line px-3 py-2 text-[13px] font-semibold" [class.text-brand-hover]="d.iso === today">{{ d.name }} {{ d.label }}{{ d.iso === today ? ' · Hoy' : '' }}</div>
              <div class="flex min-h-64 flex-col gap-2 p-2">
                @for (v of byDay().get(d.iso) ?? []; track v.id) {
                  <button class="rounded-lg border border-line bg-surface p-2 text-left text-[13px] shadow-xs hover:border-brand" (click)="open.set(v.id)">
                    <b class="block">{{ v.time.slice(0, 5) }} · {{ v.customer }}</b>
                    <span class="muted block">{{ v.assigned }} · {{ v.city }}</span>
                    <span class="mt-1 block"><nx-status [look]="statuses[v.status]" /></span>
                  </button>
                } @empty {
                  <p class="small muted m-0 text-center">—</p>
                }
                @if (auth.can('Visits', 'Create') && d.iso >= today) {
                  <button class="btn btn-sm btn-ghost mt-auto" (click)="create.set(d.iso)" [attr.aria-label]="'Asignar visita el ' + d.label"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg></button>
                }
              </div>
            </div>
          }
        </div>
      </div>
    } @else {
      <nx-visit-table [items]="visits.value() ?? []" (open)="open.set($event)" />
    }
    @if (open(); as id) {
      <nx-visit-detail-dialog [visitId]="id" (closed)="open.set(null)" (changed)="visits.reload()" />
    }
    @if (create(); as day) {
      <nx-visit-create-dialog [date]="day" (closed)="closeCreate()" (saved)="closeCreate(); visits.reload()" />
    }
  `,
})
export class AgendaPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(VisitsApi);
  protected readonly icons = ICONS;
  protected readonly statuses = VISIT_STATUS;
  protected readonly statusKeys = Object.keys(VISIT_STATUS) as VisitStatus[];
  protected readonly monday = monday;
  protected readonly now = new Date();
  protected readonly today = isoDay(this.now);
  protected readonly mode = signal<'week' | 'list'>('week');
  protected readonly person = signal('');
  protected readonly status = signal('');
  protected readonly weekStart = signal(monday(this.now));
  protected readonly open = signal<string | null>(null);
  readonly nueva = input<string>();
  readonly fecha = input<string>();
  private readonly router = inject(Router);
  protected readonly create = linkedSignal<string | null>(() =>
    this.nueva() === 'true' && this.auth.can('Visits', 'Create') ? this.fecha() || this.today : null,
  );

  protected closeCreate(): void {
    this.create.set(null);
    if (this.nueva()) void this.router.navigateByUrl('/app/visitas/agenda', { replaceUrl: true });
  }

  protected readonly days = computed(() =>
    Array.from({ length: 6 }, (_, i) => {
      const d = new Date(this.weekStart());
      d.setDate(d.getDate() + i);
      return { iso: isoDay(d), name: DAY_NAMES[d.getDay()], label: `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}` };
    }),
  );

  protected readonly visits = rxResource({
    params: () => ({ mode: this.mode(), person: this.person(), status: this.status(), from: this.days()[0].iso, to: this.days()[5].iso }),
    stream: ({ params }) =>
      this.api.list({
        assignedUserId: params.person || undefined,
        status: params.status || undefined,
        from: params.mode === 'week' ? params.from : undefined,
        to: params.mode === 'week' ? params.to : undefined,
      }),
  });

  /** Personas con visitas (para el filtro); se toma de todas las visitas cargadas sin filtro de persona. */
  private readonly all = rxResource({ stream: () => this.api.list({}) });
  protected readonly people = computed(() => {
    const seen = new Map<string, string>();
    for (const v of this.all.value() ?? []) seen.set(v.assignedUserId, v.assigned);
    return [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
  });

  protected readonly byDay = computed(() => {
    const map = new Map<string, Visit[]>();
    for (const v of this.visitsOf()) map.set(v.date, [...(map.get(v.date) ?? []), v]);
    return map;
  });

  private visitsOf(): Visit[] {
    return (this.visits.value() ?? []).slice().sort((a, b) => a.time.localeCompare(b.time));
  }

  protected shift(days: number): void {
    const d = new Date(this.weekStart());
    d.setDate(d.getDate() + days);
    this.weekStart.set(d);
  }
}
