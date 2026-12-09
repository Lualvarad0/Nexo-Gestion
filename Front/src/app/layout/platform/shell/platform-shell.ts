import { AuthStore } from '../../../core/auth/auth-store';
import { RouterOutlet } from '@angular/router';
import { PlatformSidebar } from '../sidebar/platform-sidebar';
import { PlatformHeader } from '../header/platform-header';
import { PlatformMobileNav } from '../mobile-nav/platform-mobile-nav';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';

@Component({
  selector: 'nx-platform-shell',
  imports: [RouterOutlet, PlatformSidebar, PlatformHeader, PlatformMobileNav],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-shell.html',
  styleUrl: '../../shared/shell.css',
})
export class PlatformShell {
  protected readonly auth = inject(AuthStore);
}
