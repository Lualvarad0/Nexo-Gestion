import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideChartColumn, LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';

const BASE = '/api/inicio/propietario';
const STAGES = {
  Received: { label: 'Recibidos', color: '#94a3b8' },
  Diagnosing: { label: 'En diagnóstico', color: '#2563eb' },
  PendingApproval: { label: 'Esperando aprobación', color: '#d97706' },
  WaitingForParts: { label: 'Esperando repuesto', color: '#e11d48' },
  Repairing: { label: 'En reparación', color: '#7c3aed' },
  ReadyForDelivery: { label: 'Listos para entregar', color: '#059669' },
};

interface IncomeDay {
  date: string;
  sales: number;
  service: number;
  future: boolean;
  today: boolean;
}

interface Income {
  month: string;
  period: string;
  days: IncomeDay[];
  sales: number;
  service: number;
  goal: number | null;
  goalProgress: number | null;
}

interface Workshop {
  stages: { key: keyof typeof STAGES; total: number }[];
  total: number;
  late: number;
}

@Component({
  selector: 'nx-owner-home-sections',
  imports: [CurrencyPipe, DecimalPipe, LucideDynamicIcon, Modal, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './owner-home-sections.html',
  styleUrl: './owner-home-sections.css',
})
export class OwnerHomeSections {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthStore);
  readonly branch = input.required<string>();
  readonly period = input.required<string>();
  protected readonly icons = { ...ICONS, chart: LucideChartColumn.icon };
  protected readonly stages = STAGES;
  protected readonly goalOpen = signal(false);
  protected readonly goalSaving = signal(false);
  protected readonly goalError = signal('');
  private readonly scope = computed(() => ({ company: this.auth.workspace()?.id, branch: this.branch() }));
  protected readonly income = rxResource({
    params: () => ({ scope: this.scope(), period: this.period() }),
    stream: ({ params }) => this.http.get<Income>(BASE + '/ingresos', {
      params: this.query(params.scope.branch).set('periodo', params.period),
    }),
  });

  protected readonly workshop = rxResource({
    params: () => this.auth.can('Service') ? this.scope() : undefined,
    stream: ({ params }) => this.http.get<Workshop>(BASE + '/taller', { params: this.query(params.branch) }),
  });

  private readonly currency = new Intl.NumberFormat('es-EC', { style: 'currency', currency: 'USD' });
  private readonly date = new Intl.DateTimeFormat('es-EC', { day: 'numeric', month: 'short', timeZone: 'UTC' });
  private readonly month = new Intl.DateTimeFormat('es-EC', { month: 'long', timeZone: 'UTC' });

  protected readonly chart = computed(() => {
    if (!this.income.hasValue()) return [];
    const { days, period } = this.income.value();
    const max = Math.max(1, ...days.map(d => d.sales + d.service));
    return days.map((day, index) => {
      const date = this.date.format(new Date(day.date));
      const total = day.sales + day.service;
      const detail = day.future ? date : date + ' · ' + (total > 0 ? this.currency.format(total) : 'cerrado');
      const label = day.today ? 'hoy' : period !== 'mes' || index === 0 || (index + 1) % 5 === 0 ? day.date.slice(-2).replace(/^0/, '') : '';
      return { ...day, detail, label, salesHeight: 100 * day.sales / max, serviceHeight: 100 * day.service / max };
    });
  });

  protected readonly incomeTitle = computed(() => {
    if (!this.income.hasValue()) return 'Ingresos';
    const { month, period } = this.income.value();
    if (period === 'hoy') return 'Ingresos de hoy';
    if (period === 'semana') return 'Ingresos de esta semana';
    return 'Ingresos de ' + this.month.format(new Date(month + '-01'));
  });

  protected readonly workshopMax = computed(() => this.workshop.hasValue()
    ? Math.max(1, ...this.workshop.value().stages.map(stage => stage.total)) : 1);
  protected readonly workshopQuery = computed(() => ({ sucursalId: this.branch() || null }));

  protected openGoal(): void {
    this.goalError.set('');
    this.goalOpen.set(true);
  }

  protected async saveGoal(value: string): Promise<void> {
    if (this.goalSaving()) return;
    const amount = value.trim() === '' ? null : Number(value);
    if (amount !== null && (!Number.isFinite(amount) || amount <= 0 || amount > 999_999_999.99)) {
      this.goalError.set('Ingresa una meta válida mayor que cero.');
      return;
    }
    this.goalSaving.set(true);
    this.goalError.set('');
    try {
      await firstValueFrom(this.http.put<void>(BASE + '/meta', { amount }));
      this.goalOpen.set(false);
      this.income.reload();
    } catch (error) {
      this.goalError.set(error instanceof HttpErrorResponse && typeof error.error?.detail === 'string'
        ? error.error.detail : 'No pudimos guardar la meta.');
    } finally {
      this.goalSaving.set(false);
    }
  }

  private query(branch: string): HttpParams {
    return branch ? new HttpParams().set('sucursalId', branch) : new HttpParams();
  }
}
