import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { CalendarApi } from '../../api/calendar';
import { AuthStore } from '../../core/auth/auth-store';
import type { CalendarItem, ConflictCheck, EventType, SaveEvent } from '../../interfaces/calendar';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { Loading, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';
import { DateField } from '../../shared/date';

export const EVENT_TYPES: { value: EventType; label: string; fixed?: boolean }[] = [
  { value: 'InternalMeeting', label: 'Reunión interna' },
  { value: 'InPersonMeeting', label: 'Reunión presencial' },
  { value: 'VirtualMeeting', label: 'Reunión virtual' },
  { value: 'CompanyEvent', label: 'Evento fijo de empresa', fixed: true },
  { value: 'Holiday', label: 'Festivo', fixed: true },
];

const PLATFORMS = ['Google Meet', 'Microsoft Teams', 'Zoom', 'Otra'];

/** Crea o edita un evento propio; antes de guardar revisa choques de horario y sugiere horarios libres. */
@Component({
  selector: 'nx-event-dialog',
  imports: [DateField, Modal, Loading, FormsModule, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal [title]="item() ? 'Editar evento' : 'Nuevo evento'" subtitle="Se revisan choques con reuniones, visitas, eventos fijos y festivos" [wide]="true" (closed)="closed.emit()">
      @if (error(); as e) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
      }
      @if (check(); as c) {
        @if (c.conflicts.length) {
          <div class="alert alert-warn" role="alert">
            <svg [lucideIcon]="icons.warning" aria-hidden="true"></svg>
            <div>
              <b>Hay choques de horario.</b>
              <ul class="my-1 pl-4">
                @for (x of c.conflicts; track $index) {
                  <li>{{ x.why }}</li>
                }
              </ul>
              @if (c.suggestions.length) {
                <span class="small">Horarios libres:</span>
                <div class="mt-1 flex flex-wrap gap-1.5">
                  @for (s of c.suggestions; track $index) {
                    <button class="chip" (click)="useSlot(s.date, s.start, s.end)">{{ s.date | date: 'EEE dd/MM' : 'UTC' }} · {{ s.start.slice(0, 5) }}–{{ s.end.slice(0, 5) }}</button>
                  }
                </div>
              }
            </div>
          </div>
        }
      }
      @if (options.value(); as opt) {
        <div class="form-grid">
          <div class="field col-span-full"><label for="ev1">Título <span class="req">*</span></label><input id="ev1" class="input" [(ngModel)]="form.title" /></div>
          <div class="field">
            <label for="ev2">Tipo</label>
            <select id="ev2" class="input" [(ngModel)]="form.type" (ngModelChange)="check.set(null)">
              @for (t of types; track t.value) {
                @if (!t.fixed || opt.canCreateCompanyEvents) {
                  <option [value]="t.value">{{ t.label }}</option>
                }
              }
            </select>
          </div>
          <div class="field"><label for="ev3">Fecha</label><nx-date-field inputId="ev3" rule="agenda" required [(ngModel)]="form.date" (ngModelChange)="check.set(null)" /></div>
          @if (form.type !== 'Holiday') {
            <label class="flex items-center gap-2 self-end pb-2 text-[13px]"><input type="checkbox" [(ngModel)]="form.allDay" (ngModelChange)="check.set(null)" />Todo el día</label>
          }
          @if (!form.allDay && form.type !== 'Holiday') {
            <div class="field"><label for="ev4">Inicio</label><input id="ev4" class="input" type="time" [(ngModel)]="form.start" (ngModelChange)="check.set(null)" /></div>
            <div class="field"><label for="ev5">Fin</label><input id="ev5" class="input" type="time" [(ngModel)]="form.end" (ngModelChange)="check.set(null)" /></div>
          }
          <div class="field">
            <label for="ev6">Responsable</label>
            <select id="ev6" class="input" [(ngModel)]="form.responsibleUserId" (ngModelChange)="check.set(null)">
              @for (p of opt.people; track p.id) {
                <option [value]="p.id">{{ p.name }}</option>
              }
            </select>
          </div>
          <div class="field">
            <label for="ev7">Sucursal</label>
            <select id="ev7" class="input" [(ngModel)]="form.branchId">
              <option [ngValue]="null">Toda la empresa</option>
              @for (b of opt.branches; track b.id) {
                <option [ngValue]="b.id">{{ b.name }}</option>
              }
            </select>
          </div>
          @if (form.type !== 'CompanyEvent' && form.type !== 'Holiday') {
            <fieldset class="field col-span-full">
              <legend class="mb-1 text-[13px] font-medium">Participantes</legend>
              <div class="flex max-h-32 flex-wrap gap-1.5 overflow-y-auto">
                @for (p of opt.people; track p.id) {
                  @if (p.id !== form.responsibleUserId) {
                    <button class="chip" [class.on]="form.participants.includes(p.id)" [attr.aria-pressed]="form.participants.includes(p.id)" (click)="toggle(p.id)">{{ p.name }}</button>
                  }
                }
              </div>
            </fieldset>
            <div class="field">
              <label for="ev8">Cliente relacionado</label>
              <select id="ev8" class="input" [(ngModel)]="form.customerId">
                <option [ngValue]="null">Ninguno</option>
                @for (c of opt.customers; track c.id) {
                  <option [ngValue]="c.id">{{ c.name }}</option>
                }
              </select>
            </div>
            <div class="field">
              <label for="ev9">Sala o recurso</label>
              <input id="ev9" class="input" list="ev-resources" placeholder="Ej.: Sala de reuniones Matriz" [(ngModel)]="form.resource" (ngModelChange)="check.set(null)" />
              <datalist id="ev-resources">
                @for (r of opt.resources; track r) {
                  <option [value]="r"></option>
                }
              </datalist>
            </div>
          }
          @if (form.type === 'VirtualMeeting') {
            <div class="field">
              <label for="ev10">Plataforma</label>
              <select id="ev10" class="input" [(ngModel)]="form.platform">
                @for (p of platforms; track p) {
                  <option [value]="p">{{ p }}</option>
                }
              </select>
            </div>
            <div class="field"><label for="ev11">Enlace de la reunión <span class="req">*</span></label><input id="ev11" class="input" type="url" placeholder="https://" [(ngModel)]="form.link" /></div>
          }
          @if (form.type === 'InPersonMeeting') {
            <div class="field col-span-full"><label for="ev12">Dirección</label><input id="ev12" class="input" [(ngModel)]="form.placeAddress" /></div>
            <div class="field"><label for="ev13">Ciudad</label><input id="ev13" class="input" [(ngModel)]="form.placeCity" /></div>
            <div class="field"><label for="ev14">Referencia</label><input id="ev14" class="input" placeholder="Ej.: Segundo piso, sala 2" [(ngModel)]="form.placeReference" /></div>
          }
          @if (form.type === 'VirtualMeeting' || form.type === 'InPersonMeeting') {
            <div class="field col-span-full">
              <span class="mb-1 block text-[13px] font-medium">Invitados externos</span>
              @for (g of form.guests; track $index; let i = $index) {
                <div class="mb-1.5 flex gap-2">
                  <label class="sr-only" [for]="'gn' + i">Nombre del invitado</label>
                  <input [id]="'gn' + i" class="input flex-1" placeholder="Nombre" [(ngModel)]="g.name" />
                  <label class="sr-only" [for]="'ge' + i">Correo del invitado</label>
                  <input [id]="'ge' + i" class="input flex-1" type="email" placeholder="correo@ejemplo.com" [(ngModel)]="g.email" />
                  <button class="icon-btn size-9!" (click)="form.guests.splice(i, 1)" aria-label="Quitar invitado"><svg [lucideIcon]="icons.close" aria-hidden="true"></svg></button>
                </div>
              }
              <button class="btn btn-sm btn-ghost self-start" (click)="form.guests.push({ name: '', email: '' })"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Agregar invitado</button>
            </div>
          }
          <div class="field col-span-full"><label for="ev15">Notas</label><textarea id="ev15" class="input" rows="2" [(ngModel)]="form.notes"></textarea></div>
          <label class="col-span-full flex items-center gap-2 text-[13px]"><input type="checkbox" [(ngModel)]="form.notify" />Enviar la invitación por correo a participantes e invitados</label>
        </div>
      } @else {
        <nx-loading />
      }
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        @if (check()?.conflicts?.length) {
          <button class="btn btn-secondary" [disabled]="busy()" (click)="save(true)">Guardar de todas formas</button>
        }
        <button class="btn btn-primary" [disabled]="busy() || !form.title.trim() || !form.responsibleUserId" (click)="save(false)">Guardar evento</button>
      </ng-container>
    </nx-modal>
  `,
})
export class EventDialog implements OnInit {
  private readonly api = inject(CalendarApi);
  private readonly auth = inject(AuthStore);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly types = EVENT_TYPES;
  protected readonly platforms = PLATFORMS;
  /** Evento a editar; si se omite se crea uno nuevo. */
  readonly item = input<CalendarItem | null>(null);
  readonly date = input<string>();
  readonly closed = output();
  readonly saved = output();
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly check = signal<ConflictCheck | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected form: SaveEvent & { guests: { name: string; email: string }[] } = {
    title: '', type: 'InternalMeeting', date: '', start: '09:00', end: '10:00', allDay: false, responsibleUserId: '', participants: [], guests: [],
    branchId: null, customerId: null, resource: null, platform: 'Google Meet', link: null, placeAddress: null, placeCity: null, placeReference: null,
    notes: null, notify: true,
  };

  ngOnInit(): void {
    const e = this.item();
    if (e) {
      this.form = {
        ...this.form,
        title: e.title,
        type: (EVENT_TYPES.find((t) => t.label === e.type)?.value ?? 'InternalMeeting'),
        date: e.date,
        start: e.start.slice(0, 5),
        end: e.end.slice(0, 5),
        allDay: e.allDay,
        responsibleUserId: e.responsibleId ?? '',
        participants: e.participants.map((p) => p.id),
        guests: e.guests.map((g) => {
          const m = /^(.*) <(.*)>$/.exec(g);
          return { name: m?.[1] ?? '', email: m?.[2] ?? g };
        }),
        branchId: e.branchId,
        customerId: e.customerId,
        resource: e.resource,
        platform: e.platform ?? 'Google Meet',
        link: e.link,
        notes: e.notes,
        notify: false,
      };
    } else {
      this.form.date = this.date() ?? new Date().toISOString().slice(0, 10);
      this.form.responsibleUserId = this.auth.user()?.id ?? '';
    }
  }

  protected toggle(id: string): void {
    this.form.participants = this.form.participants.includes(id) ? this.form.participants.filter((x) => x !== id) : [...this.form.participants, id];
    this.check.set(null);
  }

  protected useSlot(date: string, start: string, end: string): void {
    this.form = { ...this.form, date, start: start.slice(0, 5), end: end.slice(0, 5), allDay: false };
    this.check.set(null);
  }

  protected async save(force: boolean): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const fixed = this.form.type === 'CompanyEvent' || this.form.type === 'Holiday';
      if (!force && !fixed) {
        const result = await firstValueFrom(
          this.api.conflicts({
            date: this.form.date,
            start: this.form.start,
            end: this.form.end,
            allDay: this.form.allDay,
            responsibleId: this.form.responsibleUserId,
            participants: this.form.participants,
            resource: this.form.resource?.trim() || null,
            excludeEventId: this.item()?.refId ?? null,
          }),
        );
        if (result.conflicts.length) {
          this.check.set(result);
          return;
        }
      }
      await firstValueFrom(
        this.api.save(this.item()?.refId ?? null, {
          ...this.form,
          participants: fixed ? [] : this.form.participants,
          guests: this.form.guests.filter((g) => g.email.trim()),
          resource: this.form.resource?.trim() || null,
          link: this.form.type === 'VirtualMeeting' ? this.form.link?.trim() || null : null,
          platform: this.form.type === 'VirtualMeeting' ? this.form.platform : null,
        }),
      );
      this.toaster.show(this.item() ? 'Evento actualizado.' : this.form.notify ? 'Evento creado e invitaciones enviadas.' : 'Evento creado.');
      this.saved.emit();
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}

