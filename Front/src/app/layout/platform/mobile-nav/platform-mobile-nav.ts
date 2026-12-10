import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { PLATFORM_NAV_GROUPS } from '../../../core/navigation';
import { ICONS } from '../../../shared/icons';
import { PlatformAccount } from '../sidebar/platform-account';

@Component({
  selector: 'nx-platform-mobile-nav',
  imports: [PlatformAccount, RouterLink, RouterLinkActive, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-mobile-nav.html',
  styleUrls: ['../../shared/mobile-nav.css', './platform-mobile-nav.css'],
})
export class PlatformMobileNav {
  protected readonly groups = PLATFORM_NAV_GROUPS;
  protected readonly icons = ICONS;
  protected readonly menuOpen = signal(false);
  protected readonly quickLinks = PLATFORM_NAV_GROUPS[0].items.slice(0, 3);
}
