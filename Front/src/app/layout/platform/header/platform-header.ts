import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { LucideDynamicIcon } from '@lucide/angular';
import { BrandMark } from '../../shared/brand';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { SupportLive } from '../../../features/support/support-live';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map } from 'rxjs';
import { PLATFORM_NAV } from '../../../core/navigation';
import { ICONS } from '../../../shared/icons';

@Component({
  selector: 'nx-platform-header',
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, LucideDynamicIcon, BrandMark, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-header.html',
  styleUrl: '../../shared/header.css',
})
export class PlatformHeader {
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly support = inject(SupportLive);
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  protected readonly sectionLabel = computed(() => {
    const segment = this.url().split(/[?#]/)[0].split('/')[2];
    if (segment === 'perfil') return 'Mi perfil';
    if (segment === 'soporte') return 'Soporte';
    return PLATFORM_NAV.find((item) => item.path === segment)?.label ?? 'Plataforma';
  });
}
