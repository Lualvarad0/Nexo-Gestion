import { CustomerVerification } from './customer-verification';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { COMPANY_SIZE, SEGMENT } from '../../shared/labels';
import type { CompanySizeKey, SegmentKey, CustomerDetail, CustomerItem, SaveCustomer } from '../../interfaces/customers';
import { Modal } from '../../shared/modal';
import { Toaster } from '../../shared/ui';
import { CustomersApi } from '../../api/customers';

/** Registrar o editar un cliente. Las clasificaciones son independientes y se combinan. */
@Component({
  selector: 'nx-customer-dialog',
  imports: [CustomerVerification, Modal, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let e = errors();
    <nx-modal [title]="customer() ? 'Editar cliente' : 'Registrar cliente'" subtitle="Las clasificaciones son independientes y se pueden combinar" [wide]="true" (closed)="closed.emit()">
      @if (error(); as message) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ message }}</div></div>
      }
      <div class="form-grid">
        <div class="field">
          <label for="k1">Nombre o razón social <span class="req">*</span></label>
          <input id="k1" class="input" placeholder="Ej.: Comercial Andrade" [(ngModel)]="form.name" [attr.aria-invalid]="!!e['name']" />
          @if (e['name']) {
            <span class="field-error"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg>{{ e['name'] }}</span>
          }
        </div>
        <div class="field">
          <label for="k2">Cédula o RUC <span class="req">*</span></label>
          <input id="k2" class="input mono" inputmode="numeric" [(ngModel)]="form.idNumber" [attr.aria-invalid]="!!e['idNumber']" />
          @if (e['idNumber']) {
            <span class="field-error"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg>{{ e['idNumber'] }}</span>
          }
        </div>
        <div class="field">
          <label for="k3">Tipo de persona</label>
          <select id="k3" class="input" [(ngModel)]="form.personType">
            <option value="Legal">Jurídica</option>
            <option value="Natural">Natural</option>
          </select>
        </div>
        <div class="field">
          <label for="k4">Tamaño de empresa</label>
          <select id="k4" class="input" [(ngModel)]="form.size" [disabled]="form.personType === 'Natural'">
            @for (s of sizes; track s) {
              <option [value]="s">{{ sizeLabel[s] }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="k5">Relación comercial</label>
          <select id="k5" class="input" [(ngModel)]="form.relationship">
            @for (r of relationships.value(); track r) {
              <option [value]="r">{{ r }}</option>
            }
          </select>
          <span class="small muted">Los tipos se configuran en Segmentos.</span>
        </div>
        <div class="field">
          <label for="k6">Segmento</label>
          <select id="k6" class="input" [(ngModel)]="form.segment">
            @for (s of segments; track s) {
              <option [value]="s">{{ segmentLook[s].label }}</option>
            }
          </select>
        </div>
        <div class="field"><label for="k7">Ciudad</label><input id="k7" class="input" [(ngModel)]="form.city" /></div>
        <div class="field"><label for="k8">Persona de contacto</label><input id="k8" class="input" [(ngModel)]="form.contactName" /></div>
        <div class="field full"><label for="k9">Dirección</label><input id="k9" class="input" [(ngModel)]="form.address" /></div>
        <div class="field"><label for="k10">Teléfono</label><input id="k10" class="input" [(ngModel)]="form.phone" /></div>
        <nx-customer-verification #verification [number]="form.idNumber" [mobile]="form.phone" [exclude]="customer()?.id" />
        <div class="field">
          <label for="k11">Correo</label>
          <input id="k11" class="input" type="email" [(ngModel)]="form.email" [attr.aria-invalid]="!!e['email']" />
          @if (e['email']) {
            <span class="field-error"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg>{{ e['email'] }}</span>
          }
        </div>
      </div>
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button class="btn btn-primary" [disabled]="busy() || !verification.local().valida" (click)="save()">{{ customer() ? 'Guardar cambios' : 'Registrar cliente' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class CustomerDialog implements OnInit {
  private readonly api = inject(CustomersApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly sizes = Object.keys(COMPANY_SIZE) as CompanySizeKey[];
  protected readonly sizeLabel = COMPANY_SIZE;
  protected readonly segments = Object.keys(SEGMENT) as SegmentKey[];
  protected readonly segmentLook = SEGMENT;

  readonly customer = input<CustomerDetail | null>(null);
  readonly initialName = input('');
  readonly closed = output<void>();
  readonly saved = output<CustomerItem>();

  protected readonly relationships = rxResource({ stream: () => this.api.relationships() });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errors = signal<Record<string, string>>({});
  protected form: SaveCustomer = {
    name: '', idNumber: '', personType: 'Legal', size: 'Medium', relationship: 'Cliente final', segment: 'New',
    city: '', address: '', phone: '', email: '', contactName: '',
  };

  ngOnInit(): void {
    const c = this.customer();
    if (!c) this.form.name = this.initialName();
    if (c) {
      this.form = {
        name: c.name, idNumber: c.idNumber, personType: c.personType, size: c.size, relationship: c.relationship, segment: c.segment,
        city: c.city, address: c.address, phone: c.phone, email: c.email, contactName: c.contactName,
      };
    }
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.errors.set({});
    try {
      const body: SaveCustomer = { ...this.form, size: this.form.personType === 'Natural' ? 'None' : this.form.size };
      const saved = await firstValueFrom(this.api.save(this.customer()?.id ?? null, body));
      this.toaster.show(this.customer() ? 'Cliente actualizado.' : 'Cliente registrado.');
      this.saved.emit(saved);
    } catch (e) {
      const error = e as ApiError;
      this.error.set(error.message);
      this.errors.set(Object.fromEntries(Object.entries(error.errors).map(([k, v]) => [k, v[0]])));
    } finally {
      this.busy.set(false);
    }
  }
}

/** Nuevo seguimiento comercial con responsable y fecha. */
@Component({
  selector: 'nx-follow-up-dialog',
  imports: [Modal, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-modal title="Nuevo seguimiento" (closed)="closed.emit()">
      @if (error(); as message) {
        <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ message }}</div></div>
      }
      <div class="form-grid">
        @if (!customerId()) {
          <div class="field full">
            <label for="fu-c">Cliente</label>
            <select id="fu-c" class="input" [(ngModel)]="form.customerId">
              <option value="">Selecciona un cliente</option>
              @for (c of customers.value(); track c.id) {
                <option [value]="c.id">{{ c.name }}</option>
              }
            </select>
          </div>
        }
        <div class="field full"><label for="fu-w">Qué hacer <span class="req">*</span></label><input id="fu-w" class="input" [(ngModel)]="form.description" /></div>
        <div class="field">
          <label for="fu-r">Responsable</label>
          <select id="fu-r" class="input" [(ngModel)]="form.responsibleId">
            @for (p of people.value(); track p.id) {
              <option [value]="p.id">{{ p.name }}</option>
            }
          </select>
        </div>
        <div class="field"><label for="fu-d">Fecha</label><input id="fu-d" class="input" type="date" [(ngModel)]="form.dueOn" /></div>
      </div>
      <ng-container footer>
        <button class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button class="btn btn-primary" [disabled]="busy()" (click)="save()">Crear seguimiento</button>
      </ng-container>
    </nx-modal>
  `,
})
export class FollowUpDialog implements OnInit {
  private readonly api = inject(CustomersApi);
  private readonly auth = inject(AuthStore);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  readonly customerId = input<string>();
  readonly closed = output<void>();
  readonly saved = output<void>();

  protected readonly customers = rxResource({ stream: () => this.api.list({}) });
  protected readonly people = rxResource({ stream: () => this.api.people() });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected form = { customerId: '', description: '', responsibleId: '', dueOn: '' };

  ngOnInit(): void {
    const due = new Date();
    due.setDate(due.getDate() + 3);
    this.form = {
      customerId: this.customerId() ?? '',
      description: '',
      responsibleId: this.auth.user()?.id ?? '',
      dueOn: due.toISOString().slice(0, 10),
    };
  }

  protected async save(): Promise<void> {
    if (!this.form.customerId || !this.form.description.trim()) {
      this.error.set('Elige el cliente y describe el seguimiento.');
      return;
    }
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.createFollowUp({ ...this.form, origin: null }), { defaultValue: undefined });
      this.toaster.show('Seguimiento creado.');
      this.saved.emit();
    } catch (e) {
      this.error.set((e as ApiError).message);
    } finally {
      this.busy.set(false);
    }
  }
}
