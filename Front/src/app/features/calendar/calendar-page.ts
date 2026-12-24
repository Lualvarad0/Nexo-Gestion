import { FieldVisitsApi } from '../../api/visits/field-visits-api';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { CalendarApi } from '../../api/calendar';
import { AuthStore } from '../../core/auth/auth-store';
import type { CalendarItem } from '../../interfaces/calendar';
import { ICONS } from '../../shared/icons';
import { MONTHS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';
import { isoDay } from '../visits/visit-dialogs';
import { EventDialog } from './event-dialog';
import { isCalendarHoliday } from './holiday';
import { DateField } from '../../shared/date';

const AREAS: { key: string; label: string; dot: string }[] = [
  { key: 'reuniones', label: 'Reuniones', dot: 'bg-brand' },
  { key: 'empresa', label: 'Empresa', dot: 'bg-ink' },
  { key: 'festivo', label: 'Festivos', dot: 'bg-brand-600' },
  { key: 'visitas', label: 'Visitas', dot: 'bg-[#c026d3]' },
  { key: 'compras', label: 'Compras', dot: 'bg-[#0891b2]' },
  { key: 'ventas', label: 'Ventas', dot: 'bg-ok' },
  { key: 'servicio', label: 'Servicio técnico', dot: 'bg-warn' },
];

/** A qué pantalla lleva un elemento que vive en otro módulo. */
const LINKS: Record<string, string> = {
  Visit: '/app/visitas',
  ExpectedReception: '/app/compras/ordenes',
  Reception: '/app/compras/recepciones',
  SalePickup: '/app/ventas/entregas',
  ServiceReady: '/app/servicio',
};

const WEEKDAYS = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];

function startOfWeek(d: Date): Date {
  const r = new Date(d.getFullYear(), d.getMonth(), d.getDate());
  r.setDate(r.getDate() - ((r.getDay() + 6) % 7));
  return r;
}

@Component({
  selector: 'nx-calendar-page',
  imports: [DateField, PageHeader, Loading, LoadError, EmptyState, Modal, EventDialog, FormsModule, RouterLink, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './calendar-page.css',
  template: `
    <nx-page-header title="Calendario" subtitle="Reuniones, visitas, recepciones, retiros y eventos de la empresa en un solo lugar" [icon]="icons.calendar">
      @if (auth.can('Calendar', 'Create')) {
        <button class="btn btn-primary" (click)="creating.set(today)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Nuevo evento</button>
      }
    </nx-page-header>
    <div class="filters">
      <div class="field">
        <span class="mb-1 block text-[13px] font-medium">Vista</span>
        <div class="flex gap-2" role="group" aria-label="Vista">
          <button class="chip" [class.on]="view() === 'month'" [attr.aria-pressed]="view() === 'month'" (click)="view.set('month')">Mes</button>
          <button class="chip" [class.on]="view() === 'week'" [attr.aria-pressed]="view() === 'week'" (click)="view.set('week')">Semana</button>
          <button class="chip" [class.on]="view() === 'list'" [attr.aria-pressed]="view() === 'list'" (click)="view.set('list')">Lista</button>
        </div>
      </div>
      <div class="field">
        <label for="cal1">Área</label>
        <select id="cal1" class="input" [ngModel]="area()" (ngModelChange)="area.set($event)">
          <option value="">Todas</option>
          @for (a of areas; track a.key) {
            <option [value]="a.key">{{ a.label }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="cal2">Persona</label>
        <select id="cal2" class="input" [ngModel]="person()" (ngModelChange)="person.set($event)">
          <option value="">Todas</option>
          @for (p of options.value()?.people; track p.id) {
            <option [value]="p.id">{{ p.name }}</option>
          }
        </select>
      </div>
    </div>

    <div class="mb-3 flex flex-wrap items-center gap-2">
      <button class="btn btn-sm btn-secondary" (click)="move(-1)" aria-label="Anterior"><svg [lucideIcon]="icons.back" aria-hidden="true"></svg></button>
      <b class="min-w-48 text-[15px]">{{ heading() }}</b>
      <button class="btn btn-sm btn-secondary" (click)="move(1)" aria-label="Siguiente"><svg [lucideIcon]="icons.back" class="rotate-180" aria-hidden="true"></svg></button>
      <button class="btn btn-sm btn-ghost" (click)="anchor.set(now)">Hoy</button>
      <span class="ml-auto flex flex-wrap gap-3">
        @for (a of areas; track a.key) {
          <span class="small muted flex items-center gap-1"><i class="inline-block size-2.5 rounded-full" [class]="a.dot"></i>{{ a.label }}</span>
        }
      </span>
    </div>

    @if (items.isLoading() && !items.hasValue()) {
      <nx-loading />
    } @else if (items.error()) {
      <nx-load-error message="No pudimos cargar el calendario." />
    } @else {
      @switch (view()) {
        @case ('list') {
          @if (items.value()?.length) {
            <div class="card">
              @for (d of listDays(); track d.date) {
                <div class="border-b border-line px-4 py-2 text-[13px] font-semibold" [class.calendar-today]="d.date === today"
                  [class.calendar-holiday]="holidays().has(d.date)" [attr.aria-current]="d.date === today ? 'date' : null">
                  {{ d.date | date: 'EEEE dd/MM/yyyy' : 'UTC' }}{{ holidays().has(d.date) ? ' · Festivo' : '' }}
                </div>
                @for (i of d.items; track i.id) {
                  <button class="flex w-full items-center gap-3 border-b border-line px-4 py-2.5 text-left hover:bg-muted/50" (click)="open.set(i)">
                    <i class="inline-block size-2.5 flex-none rounded-full" [class]="itemDot(i)"></i>
                    <span class="w-28 flex-none text-[13px]">{{ i.allDay ? 'Todo el día' : i.start.slice(0, 5) + '–' + i.end.slice(0, 5) }}</span>
                    <span class="min-w-0 flex-1"><b class="block truncate" [class.line-through]="i.status === 'Cancelled'">{{ i.title }}</b><span class="small muted">{{ i.type }} · {{ i.responsible }}</span></span>
                  </button>
                }
              }
            </div>
          } @else {
            <div class="card"><nx-empty [icon]="icons.calendar" title="Sin eventos en este período" /></div>
          }
        }
        @default {
          <div class="card overflow-x-auto">
            <div class="grid min-w-[720px] grid-cols-7">
              @for (w of weekdays; track w) {
                <div class="border-b border-line px-2 py-1.5 text-center text-[12px] font-semibold text-ink-2">{{ w }}</div>
              }
              @for (d of days(); track d.iso) {
                <div class="flex flex-col gap-1 border-r border-b border-line p-1.5 [&:nth-child(7n)]:border-r-0"
                  [attr.data-day]="d.iso" (dragover)="allowDrop($event, d.iso)" (drop)="dropVisit($event, d.iso)"
                  [class.min-h-28]="view() === 'month'" [class.min-h-96]="view() === 'week'" [class.bg-muted/40]="!d.inMonth"
                  [class.calendar-holiday]="holidays().has(d.iso)" [class.calendar-today]="d.iso === today"
                  [attr.aria-current]="d.iso === today ? 'date' : null">
                  <div class="flex flex-wrap items-center gap-x-1">
                    <span class="grid size-6 place-items-center rounded-full text-[12px]" [class.font-bold]="d.iso === today || holidays().has(d.iso)"
                      [class.muted]="!d.inMonth">{{ d.day }}</span>
                    @if (d.iso === today) { <span class="day-tag">Hoy</span> }
                    @if (holidays().has(d.iso)) { <span class="day-tag">Festivo</span> }
                    @if (auth.can('Calendar', 'Create') && d.iso >= today) {
                      <button class="ml-auto grid size-6 place-items-center rounded text-ink-3 hover:bg-muted hover:text-ink" (click)="creating.set(d.iso)"
                        [attr.aria-label]="'Nuevo evento el ' + d.iso"><svg [lucideIcon]="icons.plus" class="size-3.5" aria-hidden="true"></svg></button>
                    }
                  </div>
                  @for (i of byDay().get(d.iso) ?? []; track i.id; let n = $index) {
                    @if (view() === 'week' || n < 3) {
                      <button class="flex items-center gap-1 truncate rounded px-1 py-0.5 text-left text-[12px] hover:bg-muted"
                        [draggable]="movable(i)" (dragstart)="dragVisit($event, i)" (dragend)="dragging = null"
                        [class.font-semibold]="i.blocks" (click)="open.set(i)" [title]="i.title" [attr.data-code]="i.code">
                        <i class="inline-block size-2 flex-none rounded-full" [class]="itemDot(i)"></i>
                        @if (i.kind === 'Visit' && view() === 'week') {
                          <span class="flex min-w-0 flex-col whitespace-normal py-1" [class.line-through]="i.status === 'Cancelled'">
                            <b>{{ i.start.slice(0, 5) }} · {{ i.code }}</b>
                            <span class="truncate">{{ i.customer || i.title }}</span>
                            @if (i.status === 'Rescheduled') { <span class="text-brand">Reprogramada</span> }
                          </span>
                        } @else {
                          <span class="truncate" [class.line-through]="i.status === 'Cancelled'">{{ i.allDay ? '' : i.start.slice(0, 5) + ' ' }}{{ i.title }}</span>
                        }
                      </button>
                    } @else if (n === 3) {
                      <button class="small muted px-1 text-left hover:underline" (click)="view.set('week'); anchor.set(parse(d.iso))">+{{ (byDay().get(d.iso)?.length ?? 0) - 3 }} más</button>
                    }
                  }
                </div>
              }
            </div>
          </div>
        }
      }
    }

    @if (manualVisit(); as link) {
      <a class="btn btn-secondary" [href]="link" target="_blank" rel="noopener">Enviar aviso por WhatsApp</a>
    }
    @if (moving(); as visit) {
      <nx-modal title="Reprogramar visita" [subtitle]="visit.title" (closed)="!busy() && moving.set(null)">
        <div class="field"><label for="move-date">Fecha</label><nx-date-field inputId="move-date" rule="visita" required [(ngModel)]="targetDay" /></div>
        <div class="field"><label for="move-time">Hora</label><input id="move-time" class="input" type="time" [(ngModel)]="targetTime"></div>
        <div class="field"><label for="move-reason">Motivo</label><input id="move-reason" class="input" [(ngModel)]="moveReason" maxlength="300"></div>
        <label class="flex items-center gap-2 py-3"><input type="checkbox" [(ngModel)]="notifyVisit">Avisar al cliente según configuración</label>
        <button class="btn btn-primary" [disabled]="busy() || !moveReason.trim() || !targetTime || targetDay < today" (click)="saveMove(visit)">Guardar cambio</button>
      </nx-modal>
    }
    @if (open(); as i) {
      <nx-modal [title]="i.title" [attr.data-code]="i.code" [subtitle]="i.type + (i.code ? ' · ' + i.code : '')" (closed)="open.set(null)">
        @if (cancelling()) {
          <div class="field"><label for="cx1">Motivo de la cancelación</label><textarea id="cx1" class="input" rows="2" [(ngModel)]="cancelReason"></textarea></div>
        } @else {
          @if (i.status === 'Cancelled') {
            <div class="alert alert-err mb-3"><svg [lucideIcon]="icons.closed" aria-hidden="true"></svg><div>Evento cancelado.</div></div>
          }
          <dl class="dl">
            <dt>Cuándo</dt><dd>{{ i.date | date: 'EEEE dd/MM/yyyy' : 'UTC' }} · {{ i.allDay ? 'Todo el día' : i.start.slice(0, 5) + ' a ' + i.end.slice(0, 5) }}</dd>
            <dt>Responsable</dt><dd>{{ i.responsible }}</dd>
            @if (i.participants.length) {
              <dt>Participantes</dt><dd>{{ names(i) }}</dd>
            }
            @if (i.guests.length) {
              <dt>Invitados</dt><dd>{{ i.guests.join(', ') }}</dd>
            }
            @if (i.customer) {
              <dt>Cliente</dt><dd>{{ i.customer }}</dd>
            }
            @if (i.place) {
              <dt>Lugar</dt><dd>{{ i.place }}</dd>
            }
            @if (i.resource) {
              <dt>Sala o recurso</dt><dd>{{ i.resource }}</dd>
            }
            @if (i.branch) {
              <dt>Sucursal</dt><dd>{{ i.branch }}</dd>
            }
            @if (i.notes) {
              <dt>Detalle</dt><dd>{{ i.notes }}</dd>
            }
          </dl>
          @if (i.blocks) {
            <p class="small muted mb-0 mt-3">Este evento bloquea la agenda de todo el personal.</p>
          }
        }
        <ng-container footer>
          @if (cancelling()) {
            <button class="btn btn-secondary" (click)="cancelling.set(false)">Volver</button>
            <button class="btn btn-danger" [disabled]="busy()" (click)="cancel(i)">Cancelar evento</button>
          } @else {
            @if (i.link && i.status !== 'Cancelled') {
              <a class="btn btn-secondary" [href]="i.link" target="_blank" rel="noopener">Unirme a la reunión</a>
            }
            @if (i.kind !== 'Event' && linkFor(i); as link) {
              <a class="btn btn-secondary" [routerLink]="link" [queryParams]="i.kind === 'Visit' ? { fecha: i.date, visita: i.refId, equipo: true } : null" (click)="open.set(null)">Ver en su módulo</a>
            }
            @if (i.kind === 'Visit' && i.status !== 'Cancelled' && i.status !== 'Done') {
              @if (movable(i)) { <button class="btn btn-secondary" (click)="startMove(i, i.date)">Reprogramar visita</button> }
            }
            @if (i.canEdit) {
              <button class="btn btn-ghost text-err" (click)="cancelReason = ''; cancelling.set(true)">Cancelar evento</button>
              <button class="btn btn-secondary" (click)="editing.set(i); open.set(null)">Editar</button>
            }
            <button class="btn btn-primary" (click)="open.set(null)">Cerrar</button>
          }
        </ng-container>
      </nx-modal>
    }
    @if (creating(); as day) {
      <nx-event-dialog [date]="day" (closed)="creating.set(null)" (saved)="creating.set(null); items.reload()" />
    }
    @if (editing(); as e) {
      <nx-event-dialog [item]="e" (closed)="editing.set(null)" (saved)="editing.set(null); items.reload()" />
    }
  `,
})
export class CalendarPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(CalendarApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly areas = AREAS;
  protected readonly weekdays = WEEKDAYS;
  protected readonly now = new Date();
  protected readonly today = isoDay(this.now);
  protected readonly view = signal<'month' | 'week' | 'list'>('month');
  protected readonly anchor = signal(this.now);
  protected readonly area = signal('');
  protected readonly person = signal('');
  protected readonly open = signal<CalendarItem | null>(null);
  protected readonly creating = signal<string | null>(null);
  protected readonly editing = signal<CalendarItem | null>(null);
  protected readonly cancelling = signal(false);
  protected readonly busy = signal(false);
  protected cancelReason = '';
  protected readonly options = rxResource({ stream: () => this.api.options() });

  /** Días visibles: en mes y lista, las semanas completas que cubren el mes; en semana, de lunes a domingo. */
  protected readonly days = computed(() => {
    const a = this.anchor();
    const monthView = this.view() !== 'week';
    const first = monthView ? startOfWeek(new Date(a.getFullYear(), a.getMonth(), 1)) : startOfWeek(a);
    const count = monthView ? Math.ceil(((new Date(a.getFullYear(), a.getMonth() + 1, 0).getDate() + ((new Date(a.getFullYear(), a.getMonth(), 1).getDay() + 6) % 7)) / 7)) * 7 : 7;
    return Array.from({ length: count }, (_, i) => {
      const d = new Date(first);
      d.setDate(first.getDate() + i);
      return { iso: isoDay(d), day: d.getDate(), inMonth: !monthView || d.getMonth() === a.getMonth() };
    });
  });

  protected readonly heading = computed(() => {
    const a = this.anchor();
    if (this.view() !== 'week') return `${MONTHS[a.getMonth()]} ${a.getFullYear()}`;
    const d = this.days();
    return `Semana del ${d[0].iso.split('-').reverse().slice(0, 2).join('/')} al ${d[6].iso.split('-').reverse().slice(0, 2).join('/')}`;
  });

  protected readonly items = rxResource({
    params: () => ({ from: this.days()[0].iso, to: this.days()[this.days().length - 1].iso, area: this.area(), person: this.person() }),
    stream: ({ params }) => this.api.items({ from: params.from, to: params.to, area: params.area || undefined, personId: params.person || undefined }),
  });

  protected readonly byDay = computed(() => {
    const map = new Map<string, CalendarItem[]>();
    for (const i of this.items.value() ?? []) map.set(i.date, [...(map.get(i.date) ?? []), i]);
    return map;
  });

  protected readonly listDays = computed(() => [...this.byDay()].map(([date, items]) => ({ date, items })));
  protected readonly holidays = computed(() =>
    new Set((this.items.hasValue() ? this.items.value() : []).filter(isCalendarHoliday).map(item => item.date)),
  );

  protected move(step: number): void {
    const a = this.anchor();
    this.anchor.set(this.view() !== 'week' ? new Date(a.getFullYear(), a.getMonth() + step, 1) : new Date(a.getFullYear(), a.getMonth(), a.getDate() + 7 * step));
  }

  protected parse(iso: string): Date {
    const [y, m, d] = iso.split('-').map(Number);
    return new Date(y, m - 1, d);
  }

  protected dot(area: string): string {
    return AREAS.find((a) => a.key === area)?.dot ?? 'bg-ink-3';
  }

  private readonly field = inject(FieldVisitsApi);
  protected dragging: CalendarItem | null = null;
  protected readonly moving = signal<CalendarItem | null>(null);
  protected notifyVisit = true;
  protected readonly manualVisit = signal<string | null>(null);
  protected targetDay = '';
  protected targetTime = '';
  protected moveReason = '';

  protected movable(i: CalendarItem) {
    return i.kind === 'Visit' && !!i.refId && ['Pending','Rescheduled'].includes(i.status);
  }
  protected dragVisit(e: DragEvent, item: CalendarItem) {
    if (!this.movable(item)) return;
    this.dragging = item;
    e.dataTransfer?.setData('text/plain', item.id);
  }
  protected allowDrop(e: DragEvent, day: string) {
    if (this.dragging && day >= this.today) e.preventDefault();
  }
  protected dropVisit(e: DragEvent, day: string) {
    if (!this.dragging || day < this.today) return;
    e.preventDefault();
    this.startMove(this.dragging, day);
    this.dragging = null;
  }
  protected startMove(item: CalendarItem, day: string) {
    this.open.set(null);
    this.notifyVisit = true;
    this.targetDay = day;
    this.targetTime = item.start.slice(0, 5);
    this.moveReason = '';
    this.moving.set(item);
  }
  protected async saveMove(item: CalendarItem) {
    if (this.busy() || !item.refId) return;
    this.busy.set(true);
    try {
      const visit = await firstValueFrom(this.field.get(item.refId));
      if (visit.fecha !== item.date || visit.hora.slice(0,5) !== item.start.slice(0,5)) {
        this.moving.set(null);
        this.items.reload();
        this.toaster.show('El horario cambió. Revisa la agenda.', 'err');
        return;
      }
      const result = await firstValueFrom(this.field.move(visit, 'reprogramar', {
        fecha: this.targetDay, hora: this.targetTime, motivo: this.moveReason.trim(), avisarCliente: this.notifyVisit
      }));
      this.moving.set(null);
      this.manualVisit.set(result.whatsapp);
      this.anchor.set(this.parse(result.visita.fecha));
      this.items.reload();
      this.field.refresh();
      this.toaster.show('Visita reprogramada · ' + result.visita.hora.slice(0,5));
    } catch (e) { this.toaster.show(apiMessage(e), 'err'); }
    finally { this.busy.set(false); }
  }

  protected itemDot(item: CalendarItem): string {
    if (item.kind !== 'Visit') return this.dot(item.area);
    switch (item.type) {
      case 'Instalacion': return 'bg-brand';
      case 'Mantenimiento': return 'bg-[#7c3aed]';
      case 'RetiroEntrega': return 'bg-[#0d9488]';
      default: return 'bg-warn';
    }
  }

  protected names(i: CalendarItem): string {
    return i.participants.map((p) => p.name).join(', ');
  }

  protected linkFor(i: CalendarItem): string | null {
    return LINKS[i.kind] ?? null;
  }

  protected async cancel(i: CalendarItem): Promise<void> {
    if (!i.refId) return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.cancel(i.refId, this.cancelReason.trim() || null), { defaultValue: undefined });
      this.toaster.show('Evento cancelado.');
      this.cancelling.set(false);
      this.open.set(null);
      this.items.reload();
    } catch (e) {
      this.toaster.show(apiMessage(e), 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
