import { CustomerFlow } from '../customers/customer-quick';
import { visitLabel } from './visit-label';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, effect, inject, input, output, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { ICONS } from '../../shared/icons';
import { VISIT_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { LoadError, Loading, StatusBadge, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';
import type { CreateVisit, Visit } from '../../interfaces/visits';
import { VisitPicker, type Point } from './visit-map';
import { FieldVisitsApi, type FieldVisitType } from '../../api/visits/field-visits-api';
import { decimalAmount } from '../service/intake-form';
import { VisitsApi } from '../../api/visits';
import { DateField } from '../../shared/date';

export function isoDay(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** Asigna una visita a un colaborador. */
@Component({
  selector: 'nx-visit-create-dialog',
  imports: [DateField, VisitPicker, Modal, Loading, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal title="Asignar visita" subtitle="La persona asignada la verá en su celular" (closed)="closed.emit()">
      @if (error(); as e) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
      }
      @if (options.value(); as opt) {
        <div class="form-grid">
          <div class="field col-span-full">
            <label for="vc1">Cliente <span class="req">*</span></label>
            <select id="vc1" class="input" [ngModel]="form.customerId" (ngModelChange)="setCustomer($event)">
              <option value="" disabled>Elige un cliente</option>
              @for (c of opt.customers; track c.id) {
                <option [value]="c.id">{{ c.name }} · {{ c.idNumber }}</option>
              }
            </select>
              <button type="button" class="btn btn-secondary" (click)="newCustomer()">+ Cliente nuevo</button>
          </div>
          <div class="field">
            <label for="visit-type">Tipo de visita</label>
            <select id="visit-type" class="input" [(ngModel)]="form.visitType">
              @for (type of visitTypes; track type.value) { <option [value]="type.value">{{ type.label }}</option> }
            </select>
          </div>
          <div class="field">
            <label for="visit-place">Lugar de la visita</label>
            <select id="visit-place" class="input" [ngModel]="placeType()" (ngModelChange)="setPlace($event)">
              <option value="Customer">Dirección del cliente</option>
              @if (opt.places?.length) { <option value="Branch">Sucursal de la empresa</option> }
              <option value="Other">Otra dirección</option>
            </select>
          </div>
          @if (placeType() === 'Branch') {
            <div class="field col-span-full">
              <label for="visit-branch">Sucursal</label>
              <select id="visit-branch" class="input" [ngModel]="branchId()" (ngModelChange)="setBranch($event)">
                <option value="">Elige una sucursal</option>
                @for (place of opt.places ?? []; track place.id) { <option [value]="place.id">{{ place.name }}</option> }
              </select>
            </div>
          }
          <div class="field col-span-full"><label for="vc2">Dirección <span class="req">*</span></label><input id="vc2" class="input" [(ngModel)]="form.address" /></div>
          <nx-visit-picker class="col-span-full" (marked)="point = $event" />
          <div class="field"><label for="vc3">Ciudad</label><input id="vc3" class="input" [(ngModel)]="form.city" /></div>
          <div class="field">
            <label for="vc4">Provincia</label>
            <select id="vc4" class="input" [(ngModel)]="form.province">
              <option value="">Según la ciudad</option>
              @for (p of opt.provinces; track p) {
                <option [value]="p">{{ p }}</option>
              }
            </select>
          </div>
          <div class="field col-span-full"><label for="vc5">Motivo <span class="req">*</span></label><input id="vc5" class="input" placeholder="Ej.: Mantenimiento preventivo" [(ngModel)]="form.reason" /></div>
          <div class="field"><label for="vc6">Fecha</label><nx-date-field inputId="vc6" rule="visita" required [(ngModel)]="form.date" /></div>
          <div class="field"><label for="vc7">Hora</label><input id="vc7" class="input" type="time" [(ngModel)]="form.time" /></div>
          <label class="field">Duración estimada (minutos)<input class="input" type="number" min="15" max="480" [(ngModel)]="form.duration" /></label>
          <label class="field">Contacto<input class="input" [(ngModel)]="form.contact" maxlength="120" /></label>
          <label class="field">Teléfono<input class="input" type="tel" [(ngModel)]="form.phone" maxlength="40" /></label>
          <label class="field">Saldo por cobrar (USD)<input class="input" inputmode="decimal" [(ngModel)]="form.balance" /></label>
          <div class="field col-span-full">
            <label for="vc8">Asignar a <span class="req">*</span></label>
            <select id="vc8" class="input" [(ngModel)]="form.assignedUserId">
              <option value="" disabled>Elige a una persona</option>
              @for (p of opt.people; track p.id) {
                <option [value]="p.id">{{ p.name }} · {{ roleLabel(p.role) }}</option>
              }
            </select>
          </div>
        </div>
      } @else {
        <nx-loading />
      }
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button class="btn btn-primary" [disabled]="busy() || !form.customerId || !form.reason.trim() || !form.assignedUserId || !form.address.trim() || (placeType() === 'Branch' && !branchId())" (click)="save()">Asignar visita</button>
      </ng-container>
    </nx-modal>
  `,
})
export class VisitCreateDialog implements OnInit {
  private readonly customerFlow=inject(CustomerFlow);
  protected async newCustomer(){
    const c=await this.customerFlow.quick();
    if(c){
      this.setCustomer(c.id);
      if(this.placeType()==='Customer')this.form.phone=c.telefono??'';
      this.options.reload();
    }
  }
  private readonly api = inject(VisitsApi);
  private readonly toaster = inject(Toaster);
  protected point?: Point;
  private readonly fieldApi = inject(FieldVisitsApi);
  protected readonly icons = ICONS;
  readonly customerId = input<string>();
  readonly date = input<string>();
  readonly closed = output();
  readonly saved = output<string>();
  protected readonly options = rxResource({ stream: () => this.api.options() });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly visitTypes: { value: FieldVisitType; label: string }[] = [
    { value: 'Instalacion', label: 'Instalación' }, { value: 'Mantenimiento', label: 'Mantenimiento' },
    { value: 'RetiroEntrega', label: 'Retiro / entrega' }, { value: 'RevisionCotizacion', label: 'Revisión para cotizar' },
  ];
  protected readonly placeType = signal<CreateVisit['placeType']>('Customer');
  protected readonly branchId = signal('');
  protected form = { visitType: this.visitTypes[0].value, duration: 60, contact: '', phone: '', balance: '', customerId: '', address: '', city: '', province: '', reason: '', date: isoDay(new Date(Date.now() + 86_400_000)), time: '09:00', assignedUserId: '' };

  constructor() {
    // Con un cliente preseleccionado, completa su dirección cuando llegan las opciones.
    effect(() => {
      const opt = this.options.value();
      const id = this.customerId();
      if (!opt || !id) return;
      untracked(() => {
        if (this.form.customerId) return;
        const c = opt.customers.find((x) => x.id === id);
        this.form = { ...this.form, customerId: id, address: c?.address ?? '', city: c?.city ?? '' };
      });
    });
  }

  ngOnInit(): void {
    if (this.date()) this.form.date = this.date()!;
  }

  protected roleLabel(role: string): string {
    return ({ FieldStaff: 'Personal de campo', Technician: 'Técnico', Supervisor: 'Supervisor', Sales: 'Ventas', GeneralManager: 'Gerente general' } as Record<string, string>)[role] ?? role;
  }

  protected setPlace(type: CreateVisit['placeType']): void {
    this.placeType.set(type);
    this.branchId.set('');
    if (type === 'Customer') this.setCustomer(this.form.customerId);
    else this.setAddress('', '');
  }

  protected setBranch(id: string): void {
    this.branchId.set(id);
    const branch = this.options.value()?.places?.find(place => place.id === id);
    this.setAddress(branch?.address ?? '', branch?.city ?? '');
  }

  private setAddress(address: string, city: string): void {
    this.form = { ...this.form, address, city, province: '' };
  }

  protected setCustomer(id: string): void {
    this.form.customerId = id;
    if (this.placeType() !== 'Customer') return;
    const c = this.options.value()?.customers.find((x) => x.id === id);
    this.setAddress(c?.address ?? '', c?.city ?? '');
    this.form.phone = c?.phone ?? '';
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const form = this.form;
      const saldo = form.balance.trim() ? decimalAmount(form.balance) : 0;
      if (saldo === null || !Number.isInteger(form.duration) || form.duration < 15 || form.duration > 480) {
        this.error.set('Revisa la duración y el saldo.');
        return;
      }
      const visit = await firstValueFrom(this.fieldApi.schedule({
        ...this.point, clienteId: form.customerId, tipo: form.visitType, direccion: form.address.trim(), ciudad: form.city.trim(),
        provincia: form.province, descripcion: form.reason.trim(), tecnicoId: form.assignedUserId, fecha: form.date,
        hora: form.time, duracionMinutos: form.duration, contacto: form.contact, telefono: form.phone, saldo,
      }));
      this.fieldApi.refresh();
      const who = this.options.value()?.people.find((p) => p.id === this.form.assignedUserId)?.name ?? '';
      this.toaster.show(`Visita asignada a ${who}.`);
      this.saved.emit(visit.id);
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}

type Mode = 'view' | 'reschedule' | 'cancel';

/** Detalle de una visita para la oficina: resultado, próxima acción, adjuntos y cambios de estado. */
@Component({
  selector: 'nx-visit-detail-dialog',
  imports: [DateField, Modal, Loading, LoadError, StatusBadge, FormsModule, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (visit.value(); as v) {
      <nx-modal [title]="v.code + ' · ' + v.customer" [subtitle]="(v.date | date: 'dd/MM/yyyy' : 'UTC') + ' ' + v.time.slice(0, 5) + ' · ' + v.assigned" [wide]="true" (closed)="closed.emit()">
        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        @switch (mode()) {
          @case ('reschedule') {
            <div class="form-grid">
              <div class="field"><label for="vr1">Nueva fecha</label><nx-date-field inputId="vr1" rule="visita" required [(ngModel)]="newDate" /></div>
              <div class="field"><label for="vr2">Nueva hora</label><input id="vr2" class="input" type="time" [(ngModel)]="newTime" /></div>
              <div class="field col-span-full"><label for="vr3">Motivo</label><input id="vr3" class="input" placeholder="Ej.: Cliente pidió otro día" [(ngModel)]="reason" /></div>
            </div>
          }
          @case ('cancel') {
            <div class="field"><label for="vx1">Motivo de la cancelación <span class="req">*</span></label><textarea id="vx1" class="input" rows="3" [(ngModel)]="reason"></textarea></div>
          }
          @default {
            <div class="grid grid-cols-2 gap-4 max-md:grid-cols-1">
              <div>
                <dl class="dl">
                  <dt>Estado</dt><dd><nx-status [look]="statuses[v.status]" /></dd>
                  <dt>Dirección</dt><dd>{{ v.address }}, {{ v.city }}{{ v.province ? ', ' + v.province : '' }}</dd>
                  <dt>Contacto</dt><dd>{{ v.contactName ?? '—' }}{{ v.customerPhone ? ' · ' + v.customerPhone : '' }}</dd>
                  @if (v.visitType) { <dt>Tipo de visita</dt><dd>{{ visitLabel(v.visitType) }}</dd> }
                  <dt>Motivo</dt><dd>{{ v.reason }}</dd>
                  @if (v.startedAt) {
                    <dt>Iniciada</dt><dd>{{ v.startedAt | date: 'dd/MM/yyyy HH:mm' }}</dd>
                  }
                </dl>
                @if (v.attachments.length) {
                  <div class="mt-3 flex flex-wrap gap-1.5">
                    @for (a of v.attachments; track $index) {
                      <span class="badge tone-neutral"><svg [lucideIcon]="icons.clip" aria-hidden="true"></svg>{{ a.fileName }}</span>
                    }
                  </div>
                }
              </div>
              <div>
                <div class="field"><label for="vd1">Resultado</label><textarea id="vd1" class="input" rows="3" [disabled]="!editable(v)" [(ngModel)]="result"></textarea></div>
                <div class="field mt-2"><label for="vd2">Próxima acción</label><input id="vd2" class="input" [disabled]="!editable(v)" [(ngModel)]="nextAction" /></div>
                @if (editable(v)) {
                  <label class="btn btn-sm btn-secondary mt-2.5 cursor-pointer">
                    <svg [lucideIcon]="icons.camera" aria-hidden="true"></svg>Adjuntar foto o documento
                    <input type="file" class="sr-only" (change)="attach(v, $any($event.target))" />
                  </label>
                }
              </div>
            </div>
            @if (v.notes.length) {
              <ul class="timeline mt-4">
                @for (n of v.notes; track $index) {
                  <li><div>{{ n.text }}</div><div class="when">{{ n.at | date: 'dd/MM/yyyy HH:mm' }} · {{ n.by }}</div></li>
                }
              </ul>
            }
          }
        }
        <ng-container footer>
          @switch (mode()) {
            @case ('reschedule') {
              <button class="btn btn-secondary" (click)="mode.set('view')">Volver</button>
              <button class="btn btn-primary" [disabled]="busy() || !newDate || !newTime" (click)="run(api.reschedule(v.id, { date: newDate, time: newTime, reason: reason.trim() || null }), 'Visita ' + v.code + ' reprogramada.')">Reprogramar</button>
            }
            @case ('cancel') {
              <button class="btn btn-secondary" (click)="mode.set('view')">Volver</button>
              <button class="btn btn-danger" [disabled]="busy() || !reason.trim()" (click)="run(api.cancel(v.id, reason.trim()), 'Visita ' + v.code + ' cancelada.')">Cancelar visita</button>
            }
            @default {
              @if (v.canAct && isOpen(v)) {
                <button class="btn btn-ghost text-err" (click)="reason = ''; mode.set('cancel')">Cancelar visita</button>
                <button class="btn btn-secondary" (click)="reason = ''; mode.set('reschedule')">Reprogramar</button>
                @if (v.status !== 'Started') {
                  <button class="btn btn-secondary" [disabled]="busy()" (click)="run(api.start(v.id), 'Visita ' + v.code + ' iniciada.', false)">Marcar iniciada</button>
                }
                <button class="btn btn-primary" [disabled]="busy()" (click)="complete(v)">Guardar y marcar realizada</button>
              } @else if (v.canAct && v.status === 'Done') {
                <button class="btn btn-primary" [disabled]="busy()" (click)="run(api.progress(v.id, { result: result.trim() || null, nextAction, note: null }), 'Visita actualizada.')">Guardar</button>
              } @else {
                <button class="btn btn-primary" (click)="closed.emit()">Cerrar</button>
              }
            }
          }
        </ng-container>
      </nx-modal>
    } @else if (visit.error()) {
      <nx-modal title="Visita" (closed)="closed.emit()"><nx-load-error message="No pudimos cargar la visita." /></nx-modal>
    } @else {
      <nx-modal title="Visita" (closed)="closed.emit()"><nx-loading /></nx-modal>
    }
  `,
})
export class VisitDetailDialog {
  protected readonly visitLabel = visitLabel;
  protected readonly api = inject(VisitsApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly statuses = VISIT_STATUS;
  readonly visitId = input.required<string>();
  readonly closed = output();
  readonly changed = output();
  protected readonly mode = signal<Mode>('view');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected result = '';
  protected nextAction = '';
  protected reason = '';
  protected newDate = '';
  protected newTime = '';
  protected readonly visit = rxResource({
    params: () => this.visitId(),
    stream: ({ params }) => this.api.get(params),
  });

  constructor() {
    // Copia los valores editables cuando llega (o se recarga) la visita.
    effect(() => {
      const v = this.visit.value();
      if (!v) return;
      untracked(() => {
        this.result = v.result ?? '';
        this.nextAction = v.nextAction ?? '';
        this.newDate = v.date;
        this.newTime = v.time.slice(0, 5);
      });
    });
  }

  protected isOpen(v: Visit): boolean {
    return v.status === 'Pending' || v.status === 'Started' || v.status === 'Rescheduled';
  }

  protected editable(v: Visit): boolean {
    return v.canAct && v.status !== 'Cancelled';
  }

  protected async complete(v: Visit): Promise<void> {
    if (!this.result.trim()) {
      this.error.set('Escribe el resultado de la visita.');
      return;
    }
    await this.run(this.api.complete(v.id, { result: this.result.trim(), nextAction: this.nextAction.trim() || null, note: null }), `Visita ${v.code}: realizada.`);
  }

  protected async attach(v: Visit, input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    if (!file) return;
    await this.run(this.api.attach(v.id, file.name), 'Archivo adjuntado.', false);
    input.value = '';
  }

  protected async run(call: Observable<void>, message: string, close = true): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(call, { defaultValue: undefined });
      this.toaster.show(message);
      this.changed.emit();
      if (close) this.closed.emit();
      else {
        this.mode.set('view');
        this.visit.reload();
      }
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
