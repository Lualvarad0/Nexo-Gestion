import { ResponsiveTable } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { CONTACT_CHANNELS, SALE_DELIVERY } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { apiMessage } from './sale-dialogs';
import type { PickupItem } from '../../interfaces/sales';
import { SalesApi } from '../../api/sales';
import { DateField } from '../../shared/date';

type Action = 'history' | 'remind' | 'response' | 'deliver';

@Component({
  selector: 'nx-pickups-page',
  imports: [DateField, ResponsiveTable, PageHeader, EmptyState, Loading, LoadError, StatusBadge, Modal, FormsModule, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Entregas" subtitle="Productos vendidos pendientes de retiro y entregas registradas" [icon]="icons.truck" />
    @if (data.isLoading() && !data.hasValue()) {
      <nx-loading />
    } @else if (data.error()) {
      <nx-load-error message="No pudimos cargar las entregas." />
    } @else if (data.value(); as d) {
      <div class="alert alert-info mb-4" role="note">
        <svg [lucideIcon]="icons.bell" aria-hidden="true"></svg>
        <div>Recordatorios: primer aviso a los <b>{{ d.firstReminderDays }} días</b> de estar lista la compra y luego cada <b>{{ d.everyDays }} días</b>. El estado no cambia a entregado hasta registrar quién la retira.</div>
      </div>
      <h2 class="mt-2 mb-2.5 text-base">Pendientes de retiro</h2>
      @if (d.pending.length) {
        <div class="table-wrap">
          <table nxResponsiveTable="Entregas" class="data stack">
            <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Cliente</th><th data-rt="secundario">Productos</th><th data-rt="dato" data-rt-icon="calendar">Lista desde</th><th data-rt="dato" class="num">Días</th><th data-rt="dato">Avisos</th><th data-rt="dato">Próximo recordatorio</th><th data-rt="dato" data-rt-icon="user">Respuesta del cliente</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
            <tbody>
              @for (p of d.pending; track p.saleId) {
                <tr>
                  <td data-label="Cliente"><b>{{ p.customer }}</b><span class="sub mono">{{ p.invoice }}</span></td>
                  <td data-label="Productos">{{ p.what }}</td>
                  <td data-label="Lista desde" class="whitespace-nowrap">{{ p.readyOn | date: 'dd/MM/yyyy' : 'UTC' }}</td>
                  <td data-label="Días" class="num"><b [class.text-err]="p.days >= 7" [class.text-warn]="p.days >= 3 && p.days < 7">{{ p.days }}</b></td>
                  <td data-label="Avisos"><button class="btn btn-sm btn-ghost" (click)="open(p, 'history')">{{ p.notices.length }} aviso(s)</button></td>
                  <td data-label="Próximo" class="whitespace-nowrap">{{ p.nextReminder | date: 'dd/MM/yyyy' : 'UTC' }}</td>
                  <td data-label="Respuesta">{{ p.response ?? '—' }}</td>
                  <td data-label="Acciones">
                    @if (auth.can('Sales', 'Edit')) {
                      <div class="flex flex-wrap gap-1">
                        <button class="btn btn-sm btn-secondary" (click)="open(p, 'remind')"><svg [lucideIcon]="icons.send" aria-hidden="true"></svg>Recordar</button>
                        <button class="btn btn-sm btn-secondary" (click)="open(p, 'response')">Respuesta</button>
                        <button class="btn btn-sm btn-primary" (click)="open(p, 'deliver')">Registrar entrega</button>
                      </div>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
        <div class="card"><nx-empty [icon]="icons.ok" title="No hay pendientes de retiro" text="Cuando una venta quede pendiente de retiro aparecerá aquí con sus recordatorios." /></div>
      }
      <h2 class="mt-6 mb-2.5 text-base">Entregados recientemente</h2>
      @if (d.delivered.length) {
        <div class="table-wrap">
          <table nxResponsiveTable="Entregas" class="data stack">
            <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Factura</th><th data-rt="secundario">Cliente</th><th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="dato" data-rt-icon="pin">Ubicación</th><th data-rt="dato">Retiró</th><th data-rt="estado">Estado</th></tr></thead>
            <tbody>
              @for (s of d.delivered; track s.saleId) {
                <tr>
                  <td data-label="Factura" class="mono">{{ s.invoice }}</td>
                  <td data-label="Cliente">{{ s.customer }}</td>
                  <td data-label="Fecha" class="whitespace-nowrap">{{ s.deliveredAt | date: 'dd/MM/yyyy HH:mm' }}</td>
                  <td data-label="Ubicación">{{ s.location }}</td>
                  <td data-label="Retiró">{{ s.receivedBy ?? 'Al momento de la venta' }}</td>
                  <td data-label="Estado"><nx-status [look]="delivery.Delivered" /></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    }

    @if (selected(); as p) {
      @switch (action()) {
        @case ('history') {
          <nx-modal title="Historial de avisos y contactos" [subtitle]="p.invoice" (closed)="close()">
            <ul class="timeline">
              @for (n of p.notices; track $index) {
                <li><div><b>{{ n.channel }}</b> a {{ n.to }} · {{ n.note }}</div><div class="when">{{ n.at | date: 'dd/MM/yyyy HH:mm' }} · {{ n.by }}</div></li>
              } @empty {
                <li><div class="muted">Aún no se han enviado avisos.</div></li>
              }
            </ul>
            @if (p.response) {
              <div class="alert alert-ok mt-3"><svg [lucideIcon]="icons.ok" aria-hidden="true"></svg><div>Respuesta del cliente: {{ p.response }}</div></div>
            }
            <ng-container footer><button class="btn btn-primary" (click)="close()">Cerrar</button></ng-container>
          </nx-modal>
        }
        @case ('remind') {
          <nx-modal title="Enviar recordatorio de retiro" [subtitle]="p.customer" (closed)="close()">
            @if (error(); as e) {
              <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
            }
            <p class="mt-0">Mensaje que recibe el cliente:</p>
            <div class="card mb-3 p-3.5">Te recordamos que tu compra de la factura {{ p.invoice }} está lista para retirar. Horario: lunes a sábado de 09:00 a 18:00.</div>
            <label class="mb-2 flex items-start gap-2.5">
              <input type="checkbox" [(ngModel)]="notifyCustomer" [disabled]="!p.customerEmail" />
              <span><b>Enviar al cliente por correo</b><span class="small muted block">{{ p.customerEmail ?? 'El cliente no tiene correo registrado; avísale por teléfono y registra su respuesta.' }}</span></span>
            </label>
            <label class="flex items-start gap-2.5">
              <input type="checkbox" [(ngModel)]="notifyStaff" />
              <span><b>Notificar al responsable</b><span class="small muted block">{{ p.seller }}</span></span>
            </label>
            <ng-container footer>
              <button class="btn btn-secondary" (click)="close()">Cancelar</button>
              <button class="btn btn-primary" [disabled]="busy() || (!notifyCustomer && !notifyStaff)" (click)="run(api.remind(p.saleId, notifyCustomer, notifyStaff), 'Recordatorio enviado.')">Enviar recordatorio</button>
            </ng-container>
          </nx-modal>
        }
        @case ('response') {
          <nx-modal title="Registrar respuesta del cliente" [subtitle]="p.customer" (closed)="close()">
            @if (error(); as e) {
              <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
            }
            <div class="form-grid">
              <div class="field">
                <label for="rp1">Canal</label>
                <select id="rp1" class="input" [(ngModel)]="channel">
                  @for (c of channels; track c) {
                    <option [value]="c">{{ c }}</option>
                  }
                </select>
              </div>
              <div class="field"><label for="rp2">Retirará el</label><nx-date-field inputId="rp2" rule="entrega" [(ngModel)]="pickupOn" /></div>
              <div class="field col-span-full"><label for="rp3">Respuesta</label><textarea id="rp3" class="input" rows="3" placeholder="Ej.: Pasará su hijo con copia de la cédula" [(ngModel)]="response"></textarea></div>
            </div>
            <ng-container footer>
              <button class="btn btn-secondary" (click)="close()">Cancelar</button>
              <button class="btn btn-primary" [disabled]="busy()"
                (click)="run(api.respond(p.saleId, { channel, response: response.trim() || null, pickupOn: pickupOn || null }), 'Respuesta registrada. Sigue pendiente hasta la entrega.')">Guardar respuesta</button>
            </ng-container>
          </nx-modal>
        }
        @case ('deliver') {
          <nx-modal title="Registrar entrega" [subtitle]="p.invoice + ' · ' + p.customer" (closed)="close()">
            @if (error(); as e) {
              <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
            }
            <div class="form-grid">
              <div class="field"><label for="pd1">Nombre de quien retira <span class="req">*</span></label><input id="pd1" class="input" [(ngModel)]="receivedBy" /></div>
              <div class="field"><label for="pd2">Cédula <span class="req">*</span></label><input id="pd2" class="input mono" inputmode="numeric" [(ngModel)]="receivedById" /></div>
            </div>
            <p class="small muted mb-0">Se registra con tu usuario y la hora actual.</p>
            <ng-container footer>
              <button class="btn btn-secondary" (click)="close()">Cancelar</button>
              <button class="btn btn-primary" [disabled]="busy() || !receivedBy.trim() || !receivedById.trim()"
                (click)="run(api.deliver(p.saleId, receivedBy, receivedById), 'Entrega registrada.')">Confirmar entrega</button>
            </ng-container>
          </nx-modal>
        }
      }
    }
  `,
})
export class PickupsPage {
  protected readonly auth = inject(AuthStore);
  protected readonly api = inject(SalesApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly delivery = SALE_DELIVERY;
  protected readonly channels = CONTACT_CHANNELS;
  protected readonly data = rxResource({ stream: () => this.api.pickups() });
  protected readonly selected = signal<PickupItem | null>(null);
  protected readonly action = signal<Action>('history');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected notifyCustomer = true;
  protected notifyStaff = true;
  protected channel = CONTACT_CHANNELS[0];
  protected response = '';
  protected pickupOn = '';
  protected receivedBy = '';
  protected receivedById = '';

  protected open(p: PickupItem, action: Action): void {
    this.error.set(null);
    this.notifyCustomer = !!p.customerEmail;
    this.notifyStaff = true;
    this.channel = CONTACT_CHANNELS[0];
    this.response = '';
    this.pickupOn = p.pickupOn ?? '';
    this.receivedBy = '';
    this.receivedById = '';
    this.action.set(action);
    this.selected.set(p);
  }

  protected close(): void {
    this.selected.set(null);
  }

  protected async run(call: Observable<void>, message: string): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(call, { defaultValue: undefined });
      this.toaster.show(message);
      this.close();
      this.data.reload();
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
