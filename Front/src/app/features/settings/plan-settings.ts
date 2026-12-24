import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideCircleMinus, LucideDynamicIcon, LucideLifeBuoy } from '@lucide/angular';
import { Api } from '../../api/core';
import type { LimitState, PlanModule, PlanPayment } from '../../interfaces/platform';
import { todayInEcuador } from '../../shared/date';
import { ICONS } from '../../shared/icons';
import { LoadError, Loading } from '../../shared/ui';
import { shortDate } from '../platform/plans/plan-text';

interface MyPlan {
  name: string; tagline: string; color: string; payment: PlanPayment; until: string | null; supportHours: number; state: LimitState; graceEndsAt: string | null;
  usage: { key: 'users' | 'branches' | 'storage' | 'orders'; label: string; used: number; limit: number | null }[];
  modules: { key: PlanModule; label: string; included: boolean }[];
}

const size = (bytes: number): string => {
  const [value, unit] = bytes >= 2 ** 30 ? [bytes / 2 ** 30, 'GB'] : [bytes / 2 ** 20, 'MB'];
  return `${value.toLocaleString('es-EC', { maximumFractionDigits: value < 10 ? 1 : 0 })} ${unit}`;
};

/** El plan de la empresa: hasta cuándo, cuánto usa y qué incluye. Sin precios ni datos de pago. */
@Component({
  selector: 'nx-plan-settings',
  imports: [LoadError, Loading, LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './plan-settings.css',
  template: `
    @if (plan.error()) {
      <nx-load-error message="No pudimos cargar tu plan."><button type="button" class="btn btn-secondary" (click)="plan.reload()">Reintentar</button></nx-load-error>
    } @else if (plan.value(); as p) {
      <section class="top" [style.--pc]="p.color">
        <div class="tx"><h2>Plan {{ p.name }}{{ terms() }}</h2><p>{{ p.tagline }}</p></div>
        <a class="btn btn-primary" routerLink="/app/soporte" [queryParams]="upgrade()">Mejorar mi plan</a>
        @if (notice(); as n) { <p class="nt" role="status"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg>{{ n }}</p> }
      </section>
      <section>
        <h2>Tu uso</h2>
        <ul class="us">
          @for (u of usage(); track u.key) {
            <li><span class="ln"><span>{{ u.label }}</span><b>{{ u.text }}</b></span>
              @if (u.percent !== null) { <span class="tr" aria-hidden="true"><i [class.w]="u.percent >= 85" [class.r]="u.over" [style.width.%]="u.percent" [style.--pc]="p.color"></i></span> }</li>
          }
        </ul>
      </section>
      <section>
        <h2>Qué incluye</h2>
        <ul class="in" [style.--pc]="p.color">
          @for (m of p.modules; track m.key) { <li [class.n]="!m.included"><svg [lucideIcon]="m.included ? icons.ok : minus" aria-hidden="true"></svg>{{ m.label }}@if (!m.included) { <small>No incluido</small> }</li> }
          <li><svg [lucideIcon]="support" aria-hidden="true"></svg>Soporte en {{ p.supportHours }} horas</li>
        </ul>
      </section>
    } @else { <nx-loading /> }
  `,
})
export class PlanSettings {
  private readonly api = inject(Api);
  protected readonly icons = ICONS;
  protected readonly minus = LucideCircleMinus.icon;
  protected readonly support = LucideLifeBuoy.icon;
  protected readonly plan = rxResource({ stream: () => this.api.get<MyPlan>('/settings/plan') });
  private readonly ended = computed(() => { const until = this.plan.value()?.until; return !!until && until < todayInEcuador(); });
  protected readonly terms = computed(() => {
    const p = this.plan.value();
    if (!p || p.payment === 'Paid') return '';
    const what = p.payment === 'Trial' ? 'prueba' : 'cortesía';
    return ` · ${what}${p.until ? ` ${this.ended() ? 'terminada el' : 'hasta el'} ${shortDate(p.until)}` : ''}`;
  });
  protected readonly upgrade = computed(() => ({ nuevo: true, tipoReporte: 'Consulta', asunto: `Mejorar mi plan ${this.plan.value()?.name ?? ''}`.trim() }));
  protected readonly notice = computed(() => {
    const p = this.plan.value();
    if (p?.state === 'Grace') return `Pasaste el límite de usuarios${p.graceEndsAt ? `. Hasta el ${shortDate(new Date(Date.parse(p.graceEndsAt) - 5 * 3_600_000).toISOString())} todavía puedes invitar a alguien más` : ''}. Nadie pierde acceso.`;
    if (p?.state === 'GraceEnded') return 'Tu plan no admite más usuarios. Nadie pierde acceso, pero no puedes invitar a más personas.';
    if (p?.state === 'AtLimit') return 'Ya usas todos los usuarios de tu plan.';
    return '';
  });
  protected readonly usage = computed(() => (this.plan.value()?.usage ?? []).map((u) => {
    const show = (n: number) => u.key === 'storage' ? size(n) : n.toLocaleString('es-EC');
    return { key: u.key, label: u.label, text: u.limit === null ? `${show(u.used)} · sin límite` : `${show(u.used)} de ${show(u.limit)}`,
      percent: u.limit ? Math.min(100, (u.used / u.limit) * 100) : null, over: u.limit !== null && u.used > u.limit };
  }));
}
