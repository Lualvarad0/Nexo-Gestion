import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideChartPie, LucideUserPlus } from '@lucide/angular';
import { interval, map } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { homeGreeting } from './home-greeting';
import { HomeMetric } from './home-metric';
import { FirstSteps, FirstStepsStore } from './first-steps';
import { OwnerCashPanel } from './owner-cash';
import { OwnerTeam } from './owner-team';
import { OwnerDecisions } from './owner-decisions';
import { OwnerHomeSections } from './owner-home-sections';

const PERIODS = [
  { key: 'hoy', label: 'Hoy', description: 'hoy' },
  { key: 'semana', label: 'Semana', description: 'esta semana' },
  { key: 'mes', label: 'Mes', description: 'este mes' },
] as const;
type Period = (typeof PERIODS)[number]['key'];

interface Branch {
  id: string;
  name: string;
}

interface OwnerSummary {
  updatedAt: string;
  branches: Branch[];
  income: number | null;
  incomeChange: number | null;
  spark: number[];
  receivable: number | null;
  deliveredWithBalance: number;
  openOrders: number | null;
  readyOrders: number | null;
  lateOrders: number;
  grossMargin: number | null;
  marginChange: number | null;
  averageTicket: number | null;
  missingCosts: number;
  newCustomers: number | null;
  repeatCustomers: number | null;
  debts: { id: string; reference: string; customer: string; balance: number; service: boolean }[] | null;
}

@Component({
  selector: 'nx-inicio-propietario',
  imports: [CurrencyPipe, DecimalPipe, FirstSteps, HomeMetric, OwnerDecisions, OwnerHomeSections, OwnerTeam, OwnerCashPanel, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './owner-home-page.html',
  styleUrl: './owner-home-page.css',
})
export class InicioPropietarioComponent {
  private readonly auth = inject(AuthStore);
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly query = toSignal(this.route.queryParamMap, { requireSync: true });
  private readonly now = toSignal(interval(60_000).pipe(map(() => Date.now())), { initialValue: Date.now() });
  protected readonly canSeeCash = computed(() => this.auth.can('Sales'));
  protected readonly canSeeTeam = computed(() => this.auth.can('Team'));
  protected readonly company = this.auth.workspace;
  protected readonly icons = { ...ICONS, chartPie: LucideChartPie.icon, userPlus: LucideUserPlus.icon };
  protected readonly details = this.route.snapshot.data['receivables'] === true;
  protected readonly periods = PERIODS;
  protected readonly period = computed(() => PERIODS.find(p => p.key === this.query().get('periodo')) ?? PERIODS[2]);
  protected readonly branch = computed(() => this.query().get('sucursalId') ?? '');
  protected readonly firstSteps = inject(FirstStepsStore);
  protected readonly firstName = computed(() => this.auth.user()?.fullName.split(' ')[0] ?? '');
  protected readonly greeting = computed(() =>
    homeGreeting(new Date(this.now()), this.company()?.timeZone ?? 'America/Guayaquil', this.auth.user()?.fullName));

  protected readonly summary = rxResource({
    params: () => this.company() ? { companyId: this.company()!.id, period: this.period().key, branch: this.branch() } : undefined,
    stream: ({ params }) => {
      let query = new HttpParams().set('periodo', params.period);
      if (this.details) query = query.set('detalle', true);
      if (params.branch) query = query.set('sucursalId', params.branch);
      return this.http.get<OwnerSummary>('/api/inicio/propietario/resumen', { params: query });
    },
  });

  protected readonly branches = linkedSignal({
    source: () => ({ companyId: this.company()?.id, summary: this.summary.hasValue() ? this.summary.value() : undefined }),
    computation: ({ companyId, summary }, previous): Branch[] =>
      summary?.branches ?? (previous?.source.companyId === companyId ? previous?.value ?? [] : []),
  });

  protected readonly filters = computed(() => ({ periodo: this.period().key, sucursalId: this.branch() || null }));
  protected showSpark(values: number[]): boolean {
    return values.filter(value => value !== 0).length >= 2;
  }

  protected sparkHeight(amount: number, values: number[]): number {
    const peak = Math.max(0, ...values);
    return peak > 0 ? 100 * amount / peak : 0;
  }

  protected readonly updated = computed(() => {
    if (!this.summary.hasValue()) return '';
    const minutes = Math.max(0, Math.floor((this.now() - Date.parse(this.summary.value().updatedAt)) / 60_000));
    if (minutes === 0) return 'actualizado hace un momento';
    if (minutes < 60) return 'actualizado hace ' + minutes + ' min';
    return 'actualizado hace ' + Math.floor(minutes / 60) + ' h';
  });

  protected setPeriod(period: Period): void {
    this.updateFilters({ periodo: period });
  }

  protected setBranch(branch: string): void {
    this.updateFilters({ sucursalId: branch || null });
  }

  private updateFilters(queryParams: Record<string, string | null>): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams, queryParamsHandling: 'merge' });
  }
}
