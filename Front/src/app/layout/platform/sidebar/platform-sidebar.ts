import { RouterLink, RouterLinkActive } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { BrandMark } from '../../shared/brand';
import { ChangeDetectionStrategy, Component } from '@angular/core';
import { PLATFORM_NAV } from '../../../core/navigation';
import { ICONS } from '../../../shared/icons';

import { PlatformAccount } from './platform-account';

@Component({
  selector: 'nx-platform-sidebar',
  imports: [PlatformAccount, RouterLink, RouterLinkActive, LucideDynamicIcon, BrandMark],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-sidebar.html',
  styleUrls: ['../../shared/sidebar.css', './platform-sidebar.css'],
})
export class PlatformSidebar {
  protected readonly icons = ICONS;
  protected readonly nav = PLATFORM_NAV;
}
