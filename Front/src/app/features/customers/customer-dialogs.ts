import { ChangeDetectionStrategy, Component, OnInit, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { Toaster } from '../../shared/ui';
import { CustomersApi } from '../../api/customers';
import { DateField } from '../../shared/date';

/** Nuevo seguimiento comercial con responsable y fecha. */
@Component({
  selector: 'nx-follow-up-dialog',
  imports: [DateField, Modal, FormsModule, LucideDynamicIcon],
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
        <div class="field"><label for="fu-d">Fecha</label><nx-date-field inputId="fu-d" rule="visita" required [(ngModel)]="form.dueOn" /></div>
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
