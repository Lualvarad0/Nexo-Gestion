import { CurrencyPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { interval, map } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { homeGreeting } from './home-greeting';
import { HomeMetric } from './home-metric';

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
  salesTotal: number | null;
  salesBalance: number | null;
  openOrders: number | null;
  readyOrders: number | null;
}

@Component({
  selector: 'nx-inicio-propietario',
  imports: [CurrencyPipe, HomeMetric],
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
  protected readonly company = this.auth.workspace;
  protected readonly icons = ICONS;
  protected readonly periods = PERIODS;
  protected readonly period = computed(() => PERIODS.find(p => p.key === this.query().get('periodo')) ?? PERIODS[2]);
  protected readonly branch = computed(() => this.query().get('sucursalId') ?? '');
  protected readonly greeting = computed(() =>
    homeGreeting(new Date(this.now()), this.company()?.timeZone ?? 'America/Guayaquil', this.auth.user()?.fullName));

  protected readonly summary = rxResource({
    params: () => this.company() ? { companyId: this.company()!.id, period: this.period().key, branch: this.branch() } : undefined,
    stream: ({ params }) => {
      let query = new HttpParams().set('periodo', params.period);
      if (params.branch) query = query.set('sucursalId', params.branch);
      return this.http.get<OwnerSummary>('/api/inicio/propietario/resumen', { params: query });
    },
  });

  protected readonly branches = linkedSignal({
    source: () => ({ companyId: this.company()?.id, summary: this.summary.hasValue() ? this.summary.value() : undefined }),
    computation: ({ companyId, summary }, previous): Branch[] =>
      summary?.branches ?? (previous?.source.companyId === companyId ? previous?.value ?? [] : []),
  });

  protected readonly updated = computed(() => {
    if (!this.summary.hasValue()) return '';
    const minutes = Math.max(0, Math.floor((this.now() - Date.parse(this.summary.value().updatedAt)) / 60_000));
    return 'actualizado hace ' + minutes + ' min';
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
