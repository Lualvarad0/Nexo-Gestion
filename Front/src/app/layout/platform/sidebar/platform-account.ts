import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import type { ConnectedPosition } from '@angular/cdk/overlay';
import { BreakpointObserver } from '@angular/cdk/layout';
import { Dialog } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { LucideCircleQuestionMark, LucideDynamicIcon, LucideSettings } from '@lucide/angular';
import { AuthStore } from '../../../core/auth/auth-store';
import { ICONS } from '../../../shared/icons';

@Component({
  selector: 'nx-platform-account',
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, RouterLink, RouterLinkActive, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (auth.user(); as user) {
      <button class="platform-account" type="button" aria-label="Menú de cuenta"
        [class.platform-account-mobile]="mobile()" [class.platform-account-rail]="rail()"
        [cdkMenuTriggerFor]="account" [cdkMenuPosition]="positions()">
        <span class="platform-avatar" aria-hidden="true">{{ user.initials }}</span>
        @if (mobile()) {
          <span>Cuenta</span>
        } @else {
          <span class="platform-account-name"><strong>{{ user.fullName }}</strong><small>Superadministrador</small></span>
          <svg [lucideIcon]="icons.chevronDown" aria-hidden="true"></svg>
        }
      </button>
      <ng-template #account>
        <div class="menu-panel platform-account-menu" cdkMenu aria-label="Cuenta">
          <div class="platform-account-summary">
            <span class="platform-avatar" aria-hidden="true">{{ user.initials }}</span>
            <div><strong>{{ user.fullName }}</strong><small>{{ user.email }}</small><small>Superadministrador</small></div>
          </div>
          <a cdkMenuItem routerLink="/plataforma/perfil" routerLinkActive="platform-account-active" ariaCurrentWhenActive="page">
            <svg [lucideIcon]="icons.user" aria-hidden="true"></svg>Mi perfil
          </a>
          <a cdkMenuItem routerLink="/plataforma/configuracion" routerLinkActive="platform-account-active" ariaCurrentWhenActive="page" aria-keyshortcuts="Control+,">
            <svg [lucideIcon]="settings" aria-hidden="true"></svg>Configuración @if (!mobile()) { <kbd aria-hidden="true">Ctrl ,</kbd> }
          </a>
          <button cdkMenuItem type="button" (cdkMenuItemTriggered)="help()">
            <svg [lucideIcon]="helpIcon" aria-hidden="true"></svg>Ayuda
          </button>
          <hr />
          <button cdkMenuItem type="button" class="platform-account-logout" (cdkMenuItemTriggered)="logout()">
            <svg [lucideIcon]="icons.logout" aria-hidden="true"></svg>Cerrar sesión
          </button>
        </div>
      </ng-template>
    }
  `,
  styles: [`
    :host { display: block; width: 100%; min-width: 0; }
    .platform-account { display: flex; align-items: center; gap: .55rem; min-height: 44px; width: 100%; color: inherit; text-align: left; border-radius: .5rem; }
    .platform-account:focus-visible { outline-offset: 2px; }
    .platform-account-name, .platform-account-summary div { display: grid; min-width: 0; flex: 1; }
    .platform-account-name :is(strong, small), .platform-account-summary :is(strong, small) { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .platform-account svg { width: 1rem; height: 1rem; flex: none; }
    .platform-avatar { display: grid; place-items: center; border-radius: 100%; width: 2rem; height: 2rem; flex: none; background: var(--color-brand-100); color: var(--color-brand-700); font-weight: 600; }
    .platform-account-mobile { flex-direction: column; justify-content: center; gap: 2px; min-height: 58px; font-size: 11px; color: var(--color-ink-2); }
    .platform-account-mobile .platform-avatar { width: 1.5rem; height: 1.5rem; }
    .platform-account-rail { justify-content: center; }
    .platform-account-rail :is(.platform-account-name, svg) { display: none; }
    .platform-account-menu { width: 230px; max-width: calc(100vw - 16px); border-radius: 12px; }
    .platform-account-summary { display: flex; gap: .5rem; padding: .5rem; }
    .platform-account-menu hr { border-color: var(--color-line); margin: .25rem 0; }
    .platform-account-menu .platform-account-logout { color: var(--color-err); }
    .platform-account-menu kbd { margin-left: auto; border: 1px solid var(--color-line); border-radius: 5px; padding: 0 5px; color: var(--color-ink-2); font: 11px/1.6 var(--font-sans); }
    .platform-account-active { background: var(--color-brand-50); }
  `],
})
export class PlatformAccount {
  protected readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly dialogs = inject(Dialog);
  protected readonly icons = ICONS;
  protected readonly settings = LucideSettings.icon;
  protected readonly helpIcon = LucideCircleQuestionMark.icon;
  readonly mobile = input(false);
  private readonly range = toSignal(inject(BreakpointObserver).observe('(min-width: 641px) and (max-width: 1100px)'));
  protected readonly rail = computed(() => !this.mobile() && !!this.range()?.matches);
  protected readonly positions = computed<ConnectedPosition[]>(() => this.rail()
    ? [{ originX: 'end', originY: 'bottom', overlayX: 'start', overlayY: 'bottom', offsetX: 8 }]
    : [{ originX: 'end', originY: 'top', overlayX: 'end', overlayY: 'bottom', offsetY: -6 }]);

  protected async help(): Promise<void> {
    const { PlatformHelp } = await import('../help-dialog');
    this.dialogs.open(PlatformHelp, { hasBackdrop: false, disableClose: true, ariaLabel: 'Ayuda' });
  }

  protected async logout(): Promise<void> {
    await this.auth.logout();
    await this.router.navigateByUrl('/ingresar', { replaceUrl: true });
  }
}
