import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { BUSINESS_ACTIVITIES, type CompanyItem } from '../../interfaces/platform/platform-contracts';
import { ICONS } from '../../shared/icons';
import { COMPANY_STATUS, PLAN_LABEL } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { LoadError, Loading, StatusBadge, Toaster } from '../../shared/ui';
import { AuditHistory } from './audit/audit-history';
import { CompanyControlSummary } from './company-control-summary';
import { CompaniesPage } from './companies-page';
import { InvitationsPage } from './invitations-page';
import { PlatformRelativeDate } from './platform-relative-date';
import { PlatformTeamPage } from './platform-team-page';

interface CompanySummary {
  company: CompanyItem;
  customers: number;
  products: number;
  serviceOrders: number;
  currency: string;
  timeZone: string;
  orders30Days: number;
  ordersVariation: number | null;
  sales30Days: number;
  salesVariation: number | null;
  dailyOrders: number[];
  dailySales: number[];
  nextCharge: string | null;
  health: { text: string; tone: 'green' | 'amber' | 'red' }[];
}

@Component({
  selector: 'nx-platform-company',
  imports: [AuditHistory, CompaniesPage, InvitationsPage, LoadError, Loading, PlatformTeamPage, RouterLink, StatusBadge,
    DatePipe, DecimalPipe, FormsModule, LucideDynamicIcon, Modal, PlatformRelativeDate, CompanyControlSummary],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-company-page.html',
  styleUrl: './platform-company-page.css',
})
export class PlatformCompanyPage {
  private readonly router = inject(Router);
  private readonly http = inject(HttpClient);
  private readonly query = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });
  private readonly toaster = inject(Toaster);
  private readonly auth = inject(AuthStore);
  readonly company = input.required<string>();
  readonly tab = input('');
  protected readonly data = rxResource({
    params: this.company,
    stream: ({ params }) => this.http.get<CompanySummary>(`/api/plataforma/empresas/${params}/resumen`),
  });
  protected readonly icons = ICONS;
  protected readonly activities = BUSINESS_ACTIVITIES;
  protected readonly plans = PLAN_LABEL;
  protected readonly tabs = [
    { path: 'resumen', label: 'Resumen', icon: ICONS.grid },
    { path: 'usuarios', label: 'Usuarios y accesos', icon: ICONS.users },
    { path: 'modulos', label: 'Módulos y funciones', icon: ICONS.box },
    { path: 'plan', label: 'Plan y facturación', icon: ICONS.package },
    { path: 'datos', label: 'Datos y respaldos', icon: ICONS.inbox },
    { path: 'tecnica', label: 'Configuración técnica', icon: ICONS.wrench },
    { path: 'historial', label: 'Historial', icon: ICONS.history },
    { path: 'riesgo', label: 'Zona de riesgo', icon: ICONS.warning },
  ];
  protected readonly section = computed(() => {
    const legacy = { equipo: 'usuarios', historial: 'historial', invitaciones: 'invitaciones' };
    const current = this.query().get('seccion') ?? legacy[this.tab() as keyof typeof legacy];
    return this.tabs.some(tab => tab.path === current) || current === 'invitaciones' ? current : 'resumen';
  });
  protected readonly sectionLabel = computed(() => this.tabs.find(tab => tab.path === this.section())?.label);
  protected readonly action = signal<'notice' | 'support' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected form = { subject: '', message: '', reason: '', duration: 30, asOwner: false, readOnly: true };

  protected status(company: CompanyItem) {
    const labels = { Active: 'Activa', Pending: 'Por activar', Suspended: 'Suspendida', Archived: 'Archivada' };
    return { ...COMPANY_STATUS[company.status], label: labels[company.status] };
  }

  protected async copy(slug: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(slug);
      this.toaster.show('Identificador copiado.');
    } catch {
      this.toaster.show('No se pudo copiar el identificador.', 'err');
    }
  }

  protected exportSummary(summary: CompanySummary): void {
    const link = document.createElement('a');
    const blob = new Blob([JSON.stringify(summary, null, 2)], { type: 'application/json' });
    link.href = URL.createObjectURL(blob);
    link.download = summary.company.slug + '-resumen.json';
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
  }

  protected runControl(id: string): void {
    if (id === 'support' || id === 'owner') {
      this.open('support', id === 'owner');
      return;
    }
    if (id === 'password') {
      void this.router.navigate(['/plataforma/usuarios'], { queryParams: { empresa: this.company() } });
      return;
    }
    const seccion = id === 'suspend' || id === 'archive' ? 'riesgo' : id;
    void this.router.navigate(['/plataforma/empresas', this.company()], { queryParams: { seccion } });
  }

  protected open(action: 'notice' | 'support', asOwner = false): void {
    this.form = { subject: '', message: '', reason: '', duration: 30, asOwner, readOnly: true };
    this.error.set('');
    this.action.set(action);
  }

  protected async submit(): Promise<void> {
    const action = this.action();
    const reason = this.form.reason.trim();
    if (!action || this.busy() || reason.length < 8) return;
    this.busy.set(true);
    this.error.set('');
    try {
      if (action === 'support') {
        await this.auth.startSupport(this.company(), reason, Number(this.form.duration), null, {
          asOwner: this.form.asOwner, readOnly: this.form.readOnly,
        });
        await this.router.navigateByUrl('/app/inicio');
      } else {
        const result = await firstValueFrom(this.http.post<{ sent: number }>('/api/plataforma/empresas/avisos', {
          companyIds: [this.company()], subject: this.form.subject.trim(), message: this.form.message.trim(), reason,
        }));
        if (!result.sent) throw new Error('No se pudo enviar el aviso al propietario.');
        this.toaster.show('Aviso enviado.');
      }
      this.action.set(null);
    } catch (error) {
      this.error.set((error as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
