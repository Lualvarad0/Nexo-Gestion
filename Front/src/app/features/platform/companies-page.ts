import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom, map } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import type { CompanyDirectoryPage, CompanyItem, CompanyPlan, CompanyStatus } from '../../interfaces/platform';
import { BUSINESS_ACTIVITIES, type BusinessActivity } from '../../interfaces/platform/platform-contracts';
import { ICONS } from '../../shared/icons';
import { COMPANY_STATUS, COUNTRIES, INVITATION_STATE, PLAN_LABEL } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { Pager } from './pager';
import { PlatformApi } from '../../api/platform';
import { ConfirmDialogService } from '../../shared/confirm-dialog';

type Dialog =
  | { kind: 'edit'; company: CompanyItem }
  | { kind: 'suspend'; company: CompanyItem }
  | { kind: 'reactivate'; company: CompanyItem }
  | { kind: 'archive' | 'restore'; company: CompanyItem }
  | { kind: 'support'; company: CompanyItem };

@Component({
  selector: 'nx-companies-page',
  imports: [PageHeader, StatusBadge, EmptyState, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon, DatePipe, CdkMenuTrigger, CdkMenu, CdkMenuItem, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './companies-page.html',
  styleUrls: ['./platform.css', './platform-panels.css', './companies-page.css'],
})
export class CompaniesPage {
  private readonly api = inject(PlatformApi);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  private readonly confirmDialog = inject(ConfirmDialogService);
  protected readonly icons = ICONS;
  protected readonly statusLook = COMPANY_STATUS;
  protected readonly invitationLook = INVITATION_STATE;
  protected readonly planLabel = PLAN_LABEL;
  protected readonly countries = COUNTRIES;
  protected readonly plans: CompanyPlan[] = ['Basic', 'Professional', 'Enterprise'];
  protected readonly statusChips: { value: CompanyStatus | ''; label: string }[] = [
    { value: '', label: 'Todas' },
    { value: 'Active', label: 'Activas' },
    { value: 'Pending', label: 'Por activar' },
    { value: 'Suspended', label: 'Suspendidas' },
  ];
  protected readonly dateOptions = this.buildDateOptions();

  readonly estado = input<string>();
  readonly buscar = input<string>();
  readonly companyScope = input<string>();
  readonly changed = output();
  readonly giro = input<BusinessActivity | 'Unspecified'>();
  protected readonly activity = linkedSignal<BusinessActivity | 'Unspecified' | ''>(() => this.giro() ?? '');
  protected readonly activityLabels = BUSINESS_ACTIVITIES;
  protected readonly activities = Object.entries(BUSINESS_ACTIVITIES);
  protected readonly search = linkedSignal(() => this.buscar() ?? '');
  protected readonly status = linkedSignal<CompanyStatus | ''>(() => (this.estado() as CompanyStatus) ?? '');
  protected readonly from = signal('');
  protected readonly sort = signal<'name' | 'recent'>('name');
  protected readonly hideTestSpaces = signal(true);
  protected readonly pageSize = 10;
  protected readonly page = linkedSignal({ source: () => [this.search(), this.status(), this.from(), this.sort(), this.activity(), this.hideTestSpaces()], computation: () => 0 });

  protected readonly companies = rxResource({
    params: () => ({ search: this.search(), status: this.status(), from: this.from(), id: this.companyScope(), page: this.page(), sort: this.sort(), includeTestSpaces: !this.hideTestSpaces() }),
    stream: ({ params }) => params.id
      ? this.api.company(params.id).pipe(map(company => ({ items: [company], total: 1, page: 0, size: 10, statusCounts: {} } satisfies CompanyDirectoryPage)))
      : this.api.companyDirectory({ search: params.search, status: params.status, createdFrom: params.from,
        includeTestSpaces: params.includeTestSpaces, page: params.page, size: 10, sort: params.sort }),
  });
  protected readonly total = computed(() => this.companies.value()?.total ?? 0);
  protected readonly visible = computed(() => (this.companies.value()?.items ?? []).filter(company =>
    !this.activity() || (company.activity ?? 'Unspecified') === this.activity()));

  protected readonly dialog = signal<Dialog | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected form = { name: '', legalName: '', contactEmail: '', country: 'Ecuador', plan: 'Professional' as CompanyPlan, activity: null as BusinessActivity | null, reason: '', note: '', duration: 30, ticket: '', confirmation: '' };

  protected open(kind: Dialog['kind'], company: CompanyItem): void {
    this.formError.set(null);
    this.form = {
      name: company.name,
      legalName: company.legalName,
      contactEmail: company.ownerEmail,
      country: company.country,
      plan: company.plan,
      activity: company.activity ?? null,
      reason: '',
      note: '',
      duration: 30,
      ticket: '',
      confirmation: '',
    };
    this.dialog.set({ kind, company });
  }

  protected clearFilters(): void {
    this.search.set('');
    this.status.set('');
    this.from.set('');
    this.activity.set('');
  }

  protected async activate(company: CompanyItem): Promise<void> {
    await this.run(() => firstValueFrom(this.api.activate(company.id)), `${company.name} activado.`);
  }

  protected statusCount(status: CompanyStatus | ''): number {
    const counts: Partial<Record<CompanyStatus, number>> = this.companies.value()?.statusCounts ?? {};
    return status ? counts[status] ?? 0 : (counts.Active ?? 0) + (counts.Pending ?? 0) + (counts.Suspended ?? 0);
  }

  protected async reactivateDirect(company: CompanyItem): Promise<void> {
    const choice = await this.confirmDialog.confirm({ title: `Reactivar ${company.name}`, message: 'Sus usuarios podrán volver a entrar con sus permisos actuales.', tone: 'success', confirmText: 'Reactivar empresa' });
    if (choice === 'confirm') await this.run(() => firstValueFrom(this.api.reactivate(company.id, null)), `${company.name} está activa nuevamente.`);
  }

  protected async resendOwnerInvitation(company: CompanyItem): Promise<void> {
    const choice = await this.confirmDialog.confirm({ title: `Reenviar invitación a ${company.name}`, message: `Se enviará una nueva invitación de propietario a ${company.ownerEmail}.`, tone: 'warning', confirmText: 'Reenviar invitación' });
    if (choice === 'confirm') await this.run(() => firstValueFrom(this.api.sendInvitation(company.id, {
      fullName: company.ownerName, email: company.ownerEmail, role: 'CompanyOwner', message: null,
    })), `Invitación enviada a ${company.ownerEmail}.`);
  }

  protected async confirm(): Promise<void> {
    const d = this.dialog();
    if (!d) return;
    const c = d.company;
    if (d.kind === 'edit') {
      await this.run(
        () => firstValueFrom(this.api.update(c.id, { name: this.form.name, legalName: this.form.legalName, contactEmail: this.form.contactEmail, country: this.form.country, plan: this.form.plan, activity: this.form.activity })),
        'Datos de la empresa actualizados.',
      );
    } else if (d.kind === 'archive' || d.kind === 'restore') {
      await this.run(() => firstValueFrom(this.api.archiveCompany(c.id, d.kind === 'archive', this.form.reason, this.form.confirmation)),
        d.kind === 'archive' ? 'Empresa archivada.' : 'Empresa restaurada en estado suspendido.');
    } else if (d.kind === 'suspend') {
      if (!this.form.reason.trim()) return this.formError.set('Escribe el motivo de la suspensión.');
      await this.run(() => firstValueFrom(this.api.suspend(c.id, this.form.reason)), `${c.name} quedó suspendido.`);
    } else if (d.kind === 'reactivate') {
      await this.run(() => firstValueFrom(this.api.reactivate(c.id, this.form.note || null)), `${c.name} está activo nuevamente.`);
    } else {
      if (!this.form.reason.trim()) return this.formError.set('El motivo es obligatorio para acceder.');
      this.busy.set(true);
      try {
        await this.auth.startSupport(c.id, this.form.reason, Number(this.form.duration), this.form.ticket || null);
        await this.router.navigateByUrl('/app/inicio');
        this.toaster.show('Acceso de soporte iniciado y registrado.', 'info');
      } catch (e) {
        this.formError.set((e as ApiError).message);
      } finally {
        this.busy.set(false);
      }
    }
  }

  protected viewHistory(company: CompanyItem): void {
    void this.router.navigate(['/plataforma/empresas', company.id, 'historial']);
  }

  protected manageInvitation(company: CompanyItem): void {
    void this.router.navigate(['/plataforma/empresas', company.id, 'invitaciones']);
  }

  private async run(action: () => Promise<unknown>, message: string): Promise<void> {
    this.busy.set(true);
    this.formError.set(null);
    try {
      await action();
      this.dialog.set(null);
      this.toaster.show(message);
      this.companies.reload();
      this.changed.emit();
    } catch (e) {
      const error = e as ApiError;
      if (this.dialog()) this.formError.set(error.message);
      else this.toaster.show(error.message, 'err');
    } finally {
      this.busy.set(false);
    }
  }

  private buildDateOptions(): { value: string; label: string }[] {
    const now = new Date();
    const iso = (d: Date) => d.toISOString().slice(0, 10);
    const show = (d: Date) => `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}`;
    const month = new Date(now.getFullYear(), now.getMonth() - 1, 1);
    const quarter = new Date(now.getFullYear(), now.getMonth() - 3, 1);
    const year = new Date(now.getFullYear(), 0, 1);
    return [
      { value: '', label: 'Cualquier fecha' },
      { value: iso(month), label: `Desde ${show(month)} (último mes)` },
      { value: iso(quarter), label: `Desde ${show(quarter)} (últimos 3 meses)` },
      { value: iso(year), label: `Desde ${show(year)} (este año)` },
    ];
  }
}
