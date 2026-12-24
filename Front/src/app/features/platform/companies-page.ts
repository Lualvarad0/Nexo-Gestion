import { HttpClient, HttpParams } from '@angular/common/http';
import { CdkMenu, CdkMenuItem, CdkMenuItemRadio, CdkMenuTrigger } from '@angular/cdk/menu';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom, map } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import type { CompanyDirectoryPage, CompanyItem, CompanyStatus } from '../../interfaces/platform';
import { BUSINESS_ACTIVITIES, type BusinessActivity } from '../../interfaces/platform/platform-contracts';
import { ICONS } from '../../shared/icons';
import { COMPANY_STATUS, COUNTRIES } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, StatusBadge, Toaster } from '../../shared/ui';
import { PlatformRelativeDate } from './platform-relative-date';
import { Pager } from './pager';
import { MobileFilters, ListSearch, accumulatePages, injectMobileList } from '../../shared/responsive';
import { PlatformApi } from '../../api/platform';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { PlanDialog } from './plans/plan-dialog';
import { termsText } from './plans/plan-text';

type Dialog =
  | { kind: 'edit'; company: CompanyItem }
  | { kind: 'suspend'; company: CompanyItem }
  | { kind: 'reactivate'; company: CompanyItem }
  | { kind: 'archive' | 'restore'; company: CompanyItem }
  | { kind: 'support' | 'copy-invitation'; company: CompanyItem };

@Component({
  selector: 'nx-companies-page',
  imports: [MobileFilters, ListSearch, NgTemplateOutlet, StatusBadge, EmptyState, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon, DatePipe, CdkMenuTrigger, CdkMenu, CdkMenuItem, CdkMenuItemRadio, Pager, PlanDialog, PlatformRelativeDate],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './companies-page.html',
  styleUrls: ['./platform.css', './platform-panels.css', './companies-page.css', './company-directory.css'],
})
export class CompaniesPage {
  private readonly api = inject(PlatformApi);
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  private readonly confirmDialog = inject(ConfirmDialogService);
  protected readonly icons = ICONS;
  protected readonly statusLook = COMPANY_STATUS;
  protected readonly countries = COUNTRIES;
  protected readonly plans = toSignal(this.api.plans(), { initialValue: [] });
  protected readonly statusChips: { value: CompanyStatus | ''; label: string }[] = [
    { value: '', label: 'Todas' },
    { value: 'Active', label: 'Activas' },
    { value: 'Pending', label: 'Por activar' },
    { value: 'Suspended', label: 'Suspendidas' },
  ];
  readonly companyScope = input<string>();
  readonly mode = input<'plan' | 'tecnica' | 'riesgo'>('tecnica');
  readonly changed = output();
  private readonly query = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly activityLabels = BUSINESS_ACTIVITIES;
  protected readonly activities = Object.entries(BUSINESS_ACTIVITIES);
  private readonly directoryStatus: Record<CompanyStatus, string> = {
    Active: 'Activa', Pending: 'Por activar', Suspended: 'Suspendida', Archived: 'Archivada',
  };
  protected readonly summaryTones = ['blue', 'green', 'amber', 'red'];
  protected readonly summaryIcons = [ICONS.building, ICONS.ok, ICONS.waiting, ICONS.ban];
  protected readonly steps = [1, 2, 3, 4];
  protected readonly search = computed(() => this.query().get('q') ?? this.query().get('buscar') ?? '');
  protected readonly status = computed(() => {
    const value = this.query().get('estado');
    return (Object.keys(this.directoryStatus) as CompanyStatus[]).find(status => status === value || this.stateParam(status) === value) ?? '';
  });
  protected readonly activity = computed(() => this.query().get('actividad') ?? this.query().get('giro') ?? '');
  protected readonly plan = computed(() => this.query().get('plan') ?? '');
  protected readonly sort = computed(() => this.query().get('orden') ?? 'actividad');
  protected readonly filters = computed(() => [
    { key: 'plan', icon: ICONS.package, label: 'Plan', value: this.plan(),
      options: [['', 'Plan'], ...this.plans().map(plan => [plan.key, plan.name])] },
    { key: 'actividad', icon: ICONS.briefcase, label: 'Actividad', value: this.activity(),
      options: [['', 'Actividad'], ['Unspecified', 'Sin rubro'], ...this.activities] },
    { key: 'orden', icon: ICONS.sort, label: 'Orden', value: this.sort(),
      options: [['actividad', 'Más activas primero'], ['nombre', 'Nombre A–Z'], ['recientes', 'Más recientes']] },
  ]);
  protected readonly listView = computed(() => this.query().get('vista') === 'lista');
  protected readonly hideTestSpaces = computed(() => this.query().get('incluirPruebas') !== 'true');
  protected readonly page = computed(() => Math.max(0, Number.parseInt(this.query().get('pagina') ?? '0', 10) || 0));
  protected readonly pageSize = 24;
  protected readonly companies = rxResource({
    params: () => ({ id: this.companyScope(), q: this.search(), estado: this.stateParam(this.status()), actividad: this.activity(),
      plan: this.plan(), orden: this.sort(), incluirPruebas: !this.hideTestSpaces(), pagina: this.page(), tamano: this.pageSize }),
    stream: ({ params: { id, ...criteria } }) => {
      if (id) return this.api.company(id).pipe(map((company): CompanyDirectoryPage => ({ items: [company], total: 1, page: 0, size: 24, statusCounts: {} })));
      let params = new HttpParams();
      for (const [key, value] of Object.entries(criteria)) {
        if (value !== null && value !== '') params = params.set(key, value);
      }
      return this.http.get<CompanyDirectoryPage>('/api/plataforma/empresas', { params });
    },
  });
  protected readonly total = computed(() => this.companies.value()?.total ?? 0);
  protected readonly mobile = injectMobileList();
  /** En móvil «Cargar más» acumula las páginas; en escritorio se ve solo la página actual. */
  private readonly accumulated = accumulatePages(() => {
    const value = this.companies.value();
    return value ? { items: value.items, first: value.page === 0 } : undefined;
  });
  protected readonly visible = computed(() => (this.mobile() ? this.accumulated() : this.companies.value()?.items ?? []));
  protected readonly attention = computed(() => !this.status() && !this.search().trim() ? this.visible().filter(c => !!c.atencion) : []);
  protected readonly remaining = computed(() => this.attention().length ? this.visible().filter(c => !c.atencion) : this.visible());
  protected readonly lastPage = computed(() => Math.max(0, Math.ceil(this.total() / this.pageSize) - 1));
  protected readonly invitationLink = signal('');
  protected readonly selection = signal<ReadonlyMap<string, CompanyItem>>(new Map());
  protected readonly pendingSelection = computed(() => [...this.selection().values()].filter(c => c.status === 'Pending'));
  protected readonly bulkAction = signal<'resend' | 'notice' | null>(null);
  protected readonly bulkBusy = signal(false);
  protected readonly bulkError = signal('');
  protected bulkForm = { subject: '', message: '', reason: '' };

  protected toggleSelection(company: CompanyItem): void {
    this.selection.update(selection => {
      const next = new Map(selection);
      if (next.has(company.id)) next.delete(company.id);
      else next.set(company.id, company);
      return next;
    });
  }

  protected clearSelection(): void {
    this.selection.set(new Map());
  }

  protected openBulk(action: 'resend' | 'notice'): void {
    this.bulkForm = { subject: '', message: '', reason: '' };
    this.bulkError.set('');
    this.bulkAction.set(action);
  }

  protected async submitBulk(): Promise<void> {
    const action = this.bulkAction();
    const reason = this.bulkForm.reason.trim();
    if (!action || this.bulkBusy() || reason.length < 8) return;
    this.bulkError.set('');
    this.bulkBusy.set(true);
    try {
      if (action === 'notice') {
        const result = await firstValueFrom(this.http.post<{ sent: number; failedIds: string[] }>('/api/plataforma/empresas/avisos', {
          companyIds: [...this.selection().keys()], subject: this.bulkForm.subject.trim(),
          message: this.bulkForm.message.trim(), reason,
        }));
        this.finishBulk(result.sent, result.failedIds);
      } else {
        const pending = this.pendingSelection();
        if (!pending.length) return;
        const confirmed = await this.confirmDialog.confirm({
          title: 'Reenviar invitaciones', message: `Se reenviará la invitación a ${this.companyCount(pending.length)} por activar.`,
          confirmText: 'Reenviar invitaciones', tone: 'warning',
        });
        if (confirmed !== 'confirm') return;
        const failed: string[] = [];
        for (const c of pending) {
          try {
            await firstValueFrom(this.api.sendInvitation(c.id, {
              fullName: c.ownerName, email: c.ownerEmail, role: 'CompanyOwner', message: null, reason, pendingOnly: true,
            }));
          } catch {
            failed.push(c.id);
          }
        }
        this.finishBulk(pending.length - failed.length, failed);
        this.companies.reload();
      }
    } catch (error) {
      this.bulkError.set((error as Error).message);
    } finally {
      this.bulkBusy.set(false);
    }
  }

  private finishBulk(sent: number, failed: string[]): void {
    this.bulkAction.set(null);
    this.selection.update(selected => new Map([...selected].filter(([id]) => failed.includes(id))));
    this.toaster.show(
      failed.length ? `Envío a ${this.companyCount(sent)}. Falló para ${this.companyCount(failed.length)}.` : `Envío a ${this.companyCount(sent)}.`,
      failed.length ? 'err' : 'info',
    );
  }

  protected exportSelection(): void {
    const header = ['Empresa', 'RUC', 'Identificador', 'Rubro', 'Ciudad', 'Propietario', 'Correo', 'Plan', 'Estado',
      'Usuarios', 'Límite', 'Órdenes 30 d', 'Último acceso', 'Paso de activación', 'Atención'];
    const rows = [...this.selection().values()].map(c => [
      c.name, c.taxId, c.slug, this.companyActivity(c), c.city, c.ownerName, c.ownerEmail, this.companyPlan(c),
      this.stateParam(c.status), c.users, c.userLimit, c.orders30Days, c.lastActivity, c.activationStep, c.atencion,
    ]);
    const csv = [header, ...rows].map(row => row.map(value => {
      const cell = String(value ?? '');
      const safe = /^[\s]*[=+\-@]|^[\t\r\n]/.test(cell) ? "'" + cell : cell;
      return '"' + safe.replaceAll('"', '""') + '"';
    }).join(',')).join('\r\n');
    const url = URL.createObjectURL(new Blob(['\uFEFF', csv], { type: 'text/csv;charset=utf-8' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = 'empresas.csv';
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  protected filter(params: Record<string, string | number | null>, resetPage = true, replaceUrl = false): void {
    void this.router.navigate([], { relativeTo: this.route, replaceUrl, queryParamsHandling: 'merge',
      queryParams: resetPage ? { pagina: null, ...params } : params });
  }

  protected updateSearch(value: string): void {
    this.filter({ q: value || null, buscar: null }, true, true);
  }

  protected filterLabel(filter: { label: string; value: string; options: string[][] }): string {
    return filter.options.find(option => option[0] === filter.value)?.[1] ?? filter.label;
  }

  protected chooseFilter(key: string, value: string): void {
    this.filter({ [key]: value && !(key === 'orden' && value === 'actividad') ? value : null,
      ...(key === 'actividad' ? { giro: null } : {}) });
  }

  protected stateParam(status: CompanyStatus | ''): string | null {
    return status ? { Active: 'activa', Pending: 'por_activar', Suspended: 'suspendida', Archived: 'archivada' }[status] : null;
  }

  protected activeStatusLabel(): string {
    return this.statusChips.find(chip => chip.value === this.status())?.label ?? 'Archivadas';
  }

  protected companyCount(total: number): string {
    return total + (total === 1 ? ' empresa' : ' empresas');
  }

  protected companyActivity(company: CompanyItem): string {
    return company.activity ? this.activityLabels[company.activity] : '';
  }

  protected companySubtitle(company: CompanyItem): string {
    return [this.companyActivity(company), company.city].filter(Boolean).join(' · ');
  }

  protected companyStatus(company: CompanyItem) {
    return { ...this.statusLook[company.status], label: this.directoryStatus[company.status] };
  }

  protected companyPlan(company: CompanyItem): string {
    return company.planName ?? 'Sin plan';
  }

  protected readonly planDialog = signal<CompanyItem | null>(null);

  protected planTerms(company: CompanyItem): string {
    const terms = company.subscription;
    return terms ? termsText(terms).replace(/^./, (letter) => letter.toUpperCase()) : 'Asígnale un plan para poder activarla';
  }

  protected planSaved(): void {
    this.planDialog.set(null);
    this.companies.reload();
    this.changed.emit();
  }

  protected initials(name: string): string {
    return name.trim().split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase();
  }

  protected activationLabel(company: CompanyItem): string {
    if (company.invitationExpired) return 'La invitación venció';
    return ['Invitación por preparar', 'Esperando al propietario', 'Invitación aceptada', 'Espacio activado'][(company.activationStep ?? 1) - 1];
  }

  protected activationProgress(company: CompanyItem): string {
    const step = `Paso ${company.activationStep ?? 1} de 4`;
    if (company.invitationExpired) return step + ' · no configuró su contraseña';
    if (company.invitation !== 'Pending' || !company.invitationSentAt) return step;
    const days = Math.max(0, Math.floor((Date.now() - Date.parse(company.invitationSentAt)) / 86_400_000));
    return step + ` · invitación enviada hace ${days} ${days === 1 ? 'día' : 'días'}`;
  }

  protected usage(company: CompanyItem): number {
    return company.userLimit ? Math.min(100, 100 * company.users / company.userLimit) : 0;
  }

  protected sparkHeight(value: number, series: number[]): number {
    return Math.max(5, 100 * value / Math.max(1, ...series));
  }

  protected readonly dialog = signal<Dialog | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected form = { name: '', legalName: '', contactEmail: '', country: 'Ecuador', activity: null as BusinessActivity | null, reason: '', note: '', duration: 30, ticket: '', confirmation: '' };

  protected open(kind: Dialog['kind'], company: CompanyItem): void {
    this.formError.set(null);
    this.invitationLink.set('');
    this.form = {
      name: company.name,
      legalName: company.legalName,
      contactEmail: company.ownerEmail,
      country: company.country,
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
    this.filter({ q: null, buscar: null, estado: null, plan: null, actividad: null, giro: null });
  }

  protected async activate(company: CompanyItem): Promise<void> {
    await this.run(() => firstValueFrom(this.api.activate(company.id)), `${company.name} activado.`);
  }

  protected statusCount(status: CompanyStatus | ''): number {
    const counts: Partial<Record<CompanyStatus, number>> = this.companies.value()?.statusCounts ?? {};
    return status ? counts[status] ?? 0 : (counts.Active ?? 0) + (counts.Pending ?? 0) + (counts.Suspended ?? 0);
  }

  protected reactivateDirect(company: CompanyItem): void { this.open('reactivate', company); }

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
    if (d.kind === 'copy-invitation') {
      await this.copyInvitation(c);
    } else if (d.kind === 'edit') {
      await this.run(
        () => firstValueFrom(this.api.update(c.id, { name: this.form.name, legalName: this.form.legalName, contactEmail: this.form.contactEmail, country: this.form.country, activity: this.form.activity })),
        'Datos de la empresa actualizados.',
      );
    } else if (d.kind === 'archive' || d.kind === 'restore') {
      await this.run(() => firstValueFrom(this.api.archiveCompany(c.id, d.kind === 'archive', this.form.reason, this.form.confirmation)),
        d.kind === 'archive' ? 'Empresa archivada.' : 'Empresa restaurada en estado suspendido.');
    } else if (d.kind === 'suspend') {
      if (!this.form.reason.trim()) return this.formError.set('Escribe el motivo de la suspensión.');
      await this.run(() => firstValueFrom(this.api.suspend(c.id, this.form.reason)), `${c.name} quedó suspendido.`);
    } else if (d.kind === 'reactivate') {
      if (this.form.note.trim().length < 8) return this.formError.set('Escribe el motivo de la reactivación.');
      await this.run(() => firstValueFrom(this.api.reactivate(c.id, this.form.note.trim())), `${c.name} está activo nuevamente.`);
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

  private async copyInvitation(company: CompanyItem): Promise<void> {
    if (this.form.reason.trim().length < 8 || this.busy()) return;
    this.busy.set(true);
    try {
      const item = await firstValueFrom(this.api.sendInvitation(company.id, {
        fullName: company.ownerName, email: company.ownerEmail, role: 'CompanyOwner',
        message: null, copyOnly: true, reason: this.form.reason.trim(),
      }));
      if (!item.invitationUrl) throw new Error('El servidor no devolvió el enlace.');
      this.invitationLink.set(item.invitationUrl);
      try {
        await navigator.clipboard.writeText(item.invitationUrl);
        this.toaster.show('Enlace copiado.');
      } catch {
        this.toaster.show('El enlace está listo para copiar.', 'info');
      }
      this.companies.reload();
    } catch (error) {
      this.formError.set((error as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
