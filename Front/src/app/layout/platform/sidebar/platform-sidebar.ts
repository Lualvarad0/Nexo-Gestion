import { HealthFeed } from '../../../features/platform/health-feed';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { BrandMark } from '../../shared/brand';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { PlatformBrand } from '../../../core/platform-brand';
import { PLATFORM_NAV_GROUPS } from '../../../core/navigation';
import { PlatformApi } from '../../../api/platform';
import { SupportLive } from '../../../features/support/support-live';
import { rxResource } from '@angular/core/rxjs-interop';

import { PlatformAccount } from './platform-account';

@Component({
  selector: 'nx-platform-sidebar',
  imports: [PlatformAccount, RouterLink, RouterLinkActive, LucideDynamicIcon, BrandMark],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-sidebar.html',
  styleUrls: ['../../shared/sidebar.css', './platform-sidebar.css'],
})
export class PlatformSidebar {
  protected readonly groups = PLATFORM_NAV_GROUPS;
  protected readonly brand = inject(PlatformBrand);
  protected readonly name = computed(() => {
    const [first, ...rest] = this.brand.value().name.split(' ');
    return [first, rest.join(' ')];
  });
  protected readonly support = inject(SupportLive);
  private readonly api = inject(PlatformApi);
  protected readonly dashboard = rxResource({ stream: () => this.api.dashboard() });

  private readonly health = toSignal(inject(HealthFeed).stream);
  protected badge(item: (typeof PLATFORM_NAV_GROUPS)[number]['items'][number]): number {
    const data = this.dashboard.value();
    if(item.path==='estado') return this.health()?.services.filter(x=>x.state!=='Operativo').length ?? 0;
    switch (item.badge) {
      case 'pendingCompanies': return data?.pending ?? 0;
      case 'expiredInvitations': return data?.expiredInvitations.length ?? 0;
      case 'openSupport': return this.support.summary.value()?.pendientes ?? this.support.unread();
      default: return 0;
    }
  }
}
