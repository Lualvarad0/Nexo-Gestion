import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SalesApi } from '../../api/sales';
import { ServiceApi } from '../../api/service';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { homeGreeting } from './home-greeting';
import { HomeMetric } from './home-metric';

@Component({
  selector: 'nx-inicio-propietario',
  imports: [CurrencyPipe, HomeMetric],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './owner-home-page.html',
  styles: `
    :host { display: flex; flex: 1; flex-direction: column; gap: 16px; min-width: 0; }
    h1 { margin: 0; font: 600 22px var(--font-display); }
    header p { margin: 2px 0 0; font-size: 13px; }
    .owner-metrics { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 12px; }
  `,
})
export class InicioPropietarioComponent {
  private readonly auth = inject(AuthStore);
  private readonly salesApi = inject(SalesApi);
  private readonly serviceApi = inject(ServiceApi);
  private readonly now = new Date();
  protected readonly company = this.auth.workspace;
  protected readonly icons = ICONS;
  protected readonly greeting = computed(() =>
    homeGreeting(this.now, this.company()?.timeZone ?? 'America/Guayaquil', this.auth.user()?.fullName));

  protected readonly sales = rxResource({
    params: () => this.auth.can('Sales') ? this.company()?.id : undefined,
    stream: () => this.salesApi.summary({}),
  });

  protected readonly service = rxResource({
    params: () => this.auth.can('Service') ? this.company()?.id : undefined,
    stream: () => this.serviceApi.summary(),
  });
}
