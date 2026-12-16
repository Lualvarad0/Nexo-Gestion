import { ResponsiveTable } from '../../shared/responsive';
import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { PAYMENT_TERMS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { PurchasingApi } from '../../api/purchasing';
import type { SaveSupplier, Supplier } from '../../interfaces/purchasing';

@Component({
  selector: 'nx-suppliers-page',
  imports: [ResponsiveTable, PageHeader, EmptyState, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Proveedores" [subtitle]="(suppliers.value()?.length ?? 0) + ' proveedores'" [icon]="icons.building">
      @if (auth.can('Purchases', 'Create')) {
        <button class="btn btn-primary" (click)="open(null)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Registrar proveedor</button>
      }
    </nx-page-header>
    @if (suppliers.isLoading() && !suppliers.hasValue()) {
      <nx-loading />
    } @else if (suppliers.error()) {
      <nx-load-error message="No pudimos cargar los proveedores." />
    } @else if (suppliers.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Proveedores" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Proveedor</th><th data-rt="secundario">RUC</th><th data-rt="dato">Contacto</th><th data-rt="dato">Condiciones</th><th data-rt="dato" class="num">Órdenes abiertas</th><th data-rt="importe" class="num">Comprado este año</th><th data-rt="accion"><span class="sr-only">Acciones</span></th></tr></thead>
          <tbody>
            @for (s of suppliers.value(); track s.id) {
              <tr>
                <td data-label="Proveedor"><b>{{ s.name }}</b></td>
                <td data-label="RUC" class="mono">{{ s.taxId ?? '—' }}</td>
                <td data-label="Contacto"><span>{{ s.contactName ?? '—' }}<span class="sub">{{ s.email ?? '' }}</span></span></td>
                <td data-label="Condiciones">{{ s.paymentTerms }}</td>
                <td data-label="Órdenes abiertas" class="num">{{ s.openOrders }}</td>
                <td data-label="Comprado" class="num">{{ s.purchasedThisYear | currency: 'USD' : 'symbol' : '1.0-0' }}</td>
                <td data-label="Acciones">
                  <div class="flex gap-1">
                    @if (auth.can('Purchases', 'Edit')) {
                      <button class="btn btn-sm btn-secondary" (click)="open(s)">Editar</button>
                    }
                    @if (auth.can('Purchases', 'Create')) {
                      <a class="btn btn-sm btn-ghost" routerLink="/app/compras/ordenes" [queryParams]="{ nueva: s.id }">Crear orden</a>
                    }
                  </div>
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card"><nx-empty [icon]="icons.building" title="Aún no hay proveedores" /></div>
    }
    @if (editing(); as target) {
      <nx-modal [title]="target === 'new' ? 'Registrar proveedor' : 'Editar proveedor'" (closed)="editing.set(null)">
        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        <div class="form-grid">
          <div class="field"><label for="pv1">Razón social <span class="req">*</span></label><input id="pv1" class="input" [(ngModel)]="form.name" /></div>
          <div class="field"><label for="pv2">RUC</label><input id="pv2" class="input mono" inputmode="numeric" [(ngModel)]="form.taxId" /></div>
          <div class="field"><label for="pv3">Contacto</label><input id="pv3" class="input" [(ngModel)]="form.contactName" /></div>
          <div class="field"><label for="pv4">Correo</label><input id="pv4" class="input" type="email" [(ngModel)]="form.email" /></div>
          <div class="field"><label for="pv5">Teléfono</label><input id="pv5" class="input" [(ngModel)]="form.phone" /></div>
          <div class="field">
            <label for="pv6">Condiciones de pago</label>
            <select id="pv6" class="input" [(ngModel)]="form.paymentTerms">
              @for (t of terms; track t) {
                <option [value]="t">{{ t }}</option>
              }
            </select>
          </div>
        </div>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="editing.set(null)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="busy() || !form.name.trim()" (click)="save()">Guardar</button>
        </ng-container>
      </nx-modal>
    }
  `,
})
export class SuppliersPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(PurchasingApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly terms = PAYMENT_TERMS;
  protected readonly suppliers = rxResource({ stream: () => this.api.suppliers() });
  protected readonly editing = signal<Supplier | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected form: SaveSupplier = { name: '', taxId: '', contactName: '', email: '', phone: '', paymentTerms: 'Contado' };

  protected open(s: Supplier | null): void {
    this.error.set(null);
    this.form = s
      ? { name: s.name, taxId: s.taxId, contactName: s.contactName, email: s.email, phone: s.phone, paymentTerms: s.paymentTerms }
      : { name: '', taxId: '', contactName: '', email: '', phone: '', paymentTerms: 'Contado' };
    this.editing.set(s ?? 'new');
  }

  protected async save(): Promise<void> {
    const target = this.editing();
    if (!target) return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.saveSupplier(target === 'new' ? null : target.id, this.form), { defaultValue: undefined });
      this.toaster.show(target === 'new' ? 'Proveedor registrado.' : 'Proveedor actualizado.');
      this.editing.set(null);
      this.suppliers.reload();
    } catch (e) {
      const err = e as ApiError;
      this.error.set([err.message, ...Object.values(err.errors).map((v) => v[0])].join(' '));
    } finally {
      this.busy.set(false);
    }
  }
}
