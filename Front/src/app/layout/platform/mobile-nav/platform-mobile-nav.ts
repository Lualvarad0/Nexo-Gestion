import { RouterLink, RouterLinkActive } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { ChangeDetectionStrategy, Component } from '@angular/core';
import { PLATFORM_NAV } from '../../../core/navigation';
import { ICONS } from '../../../shared/icons';

import { PlatformAccount } from '../sidebar/platform-account';

@Component({
  selector: 'nx-platform-mobile-nav',
  imports: [PlatformAccount, RouterLink, RouterLinkActive, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-mobile-nav.html',
  styleUrl: '../../shared/mobile-nav.css',
})
export class PlatformMobileNav {
  protected readonly nav = PLATFORM_NAV;
  protected readonly help = ICONS.help;
}
