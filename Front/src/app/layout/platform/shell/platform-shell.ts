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
  styles: `
    :host { --platform-mobile-nav-height: calc(64px + env(safe-area-inset-bottom)); }
    @media (max-width: 640px) {
      .content { padding-block-end: calc(var(--platform-mobile-nav-height) + 16px); }
    }
  `,
})
export class PlatformShell {
  protected readonly auth = inject(AuthStore);
}
