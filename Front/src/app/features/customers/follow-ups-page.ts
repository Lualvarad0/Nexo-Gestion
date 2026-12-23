import { ResponsiveTable } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { FOLLOW_UP_STATUS } from '../../shared/labels';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { FollowUpDialog } from './customer-dialogs';
import { CustomersApi } from '../../api/customers';
import type { FollowUp } from '../../interfaces/customers';

/** Tabla de seguimientos reutilizable (página de seguimientos, resumen y ficha del cliente). */
@Component({
  selector: 'nx-follow-up-table',
  imports: [ResponsiveTable, StatusBadge, EmptyState, RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (items().length) {
      <table nxResponsiveTable="Seguimientos" class="data stack">
        <thead><tr><th data-rt="titulo" data-rt-icon="user">Seguimiento</th>@if (showCustomer()) {<th data-rt="secundario">Cliente</th>}<th data-rt="dato" data-rt-icon="user">Responsable</th><th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="dato" data-rt-icon="pin">Origen</th><th data-rt="estado">Estado</th><th data-rt="accion"><span class="sr-only">Acción</span></th></tr></thead>
        <tbody>
          @for (f of items(); track f.id) {
            <tr>
              <td data-label="Seguimiento"><span>{{ f.description }}<span class="sub mono">{{ f.code }}</span></span></td>
              @if (showCustomer()) {
                <td data-label="Cliente"><a [routerLink]="['/app/clientes/directorio', f.customerId]">{{ f.customerName }}</a></td>
              }
              <td data-label="Responsable">{{ f.responsible }}</td>
              <td data-label="Fecha" class="whitespace-nowrap">{{ f.dueOn | date: 'dd/MM/yyyy' : 'UTC' }}</td>
              <td data-label="Origen">{{ f.origin }}</td>
              <td data-label="Estado"><nx-status [look]="look[f.status]" /></td>
              <td data-label="Acción">
                @if (f.status !== 'Done' && canEdit()) {
                  <button class="btn btn-sm btn-secondary" (click)="complete.emit(f)">Marcar realizado</button>
                }
              </td>
            </tr>
          }
        </tbody>
      </table>
    } @else {
      <nx-empty [icon]="icons.clipboard" title="Sin seguimientos" />
    }
  `,
})
export class FollowUpTable {
  protected readonly icons = ICONS;
  protected readonly look = FOLLOW_UP_STATUS;
  readonly items = input.required<FollowUp[]>();
  readonly showCustomer = input(true);
  readonly canEdit = input(false);
  readonly complete = output<FollowUp>();
}

@Component({
  selector: 'nx-follow-ups-page',
  imports: [PageHeader, Loading, LoadError, FollowUpTable, FollowUpDialog, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Seguimientos de clientes" subtitle="Tareas comerciales con responsable y fecha" [icon]="icons.clipboard">
      @if (auth.can('Customers', 'Create')) {
        <button class="btn btn-primary" (click)="creating.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Nuevo seguimiento</button>
      }
    </nx-page-header>
    <div class="chips mb-4" role="group" aria-label="Mostrar">
      <button class="chip" [class.on]="pendingOnly()" [attr.aria-pressed]="pendingOnly()" (click)="pendingOnly.set(true)">Pendientes</button>
      <button class="chip" [class.on]="!pendingOnly()" [attr.aria-pressed]="!pendingOnly()" (click)="pendingOnly.set(false)">Todos</button>
    </div>
    @if (items.isLoading() && !items.hasValue()) {
      <nx-loading />
    } @else if (items.error()) {
      <nx-load-error message="No pudimos cargar los seguimientos." />
    } @else {
      <div class="table-wrap"><nx-follow-up-table [items]="items.value() ?? []" [canEdit]="canEdit()" (complete)="complete($event)" /></div>
    }
    @if (creating()) {
      <nx-follow-up-dialog (closed)="creating.set(false)" (saved)="creating.set(false); items.reload()" />
    }
  `,
})
export class FollowUpsPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(CustomersApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  readonly pendientes = input<string>();
  protected readonly pendingOnly = signal(true);
  protected readonly creating = signal(false);
  protected readonly canEdit = computed(() => this.auth.can('Customers', 'Edit'));
  protected readonly items = rxResource({ params: () => this.pendingOnly(), stream: ({ params }) => this.api.followUps(undefined, params) });

  protected async complete(f: FollowUp): Promise<void> {
    try {
      await firstValueFrom(this.api.completeFollowUp(f.id), { defaultValue: undefined });
      this.toaster.show('Seguimiento realizado.');
      this.items.reload();
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    }
  }
}
