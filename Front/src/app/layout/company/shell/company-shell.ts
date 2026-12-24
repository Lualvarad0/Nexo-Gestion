import { RouterOutlet } from '@angular/router';
import { CdkTrapFocus } from '@angular/cdk/a11y';
import { BreakpointObserver } from '@angular/cdk/layout';
import { LucideDynamicIcon } from '@lucide/angular';
import { CompanySidebar } from '../sidebar/company-sidebar';
import { CompanyHeader } from '../header/company-header';
import { CompanySectionTabs } from '../section-tabs/company-section-tabs';
import { SidebarService } from '../sidebar/sidebar.service';
import { afterNextRender, ChangeDetectionStrategy, Component, computed, inject, Injector, linkedSignal, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { filter, map, timer } from 'rxjs';
import { AuthStore } from '../../../core/auth/auth-store';
import { COMPANY_NAV, type NavModule } from '../../../core/navigation';
import { ICONS } from '../../../shared/icons';
import { Toaster } from '../../../shared/ui';

@Component({
  selector: 'nx-company-shell',
  imports: [
    RouterOutlet,
    CdkTrapFocus,
    LucideDynamicIcon,
    CompanySidebar,
    CompanyHeader,
    CompanySectionTabs,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './company-shell.html',
  host: { '(document:keydown)': 'toggleRail($event)' },
  styleUrls: ['../../shared/shell.css', './company-shell.css'],
})
export class CompanyShell {
  protected readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  private readonly injector = inject(Injector);
  private readonly header = viewChild(CompanyHeader);
  protected readonly sidebar = inject(SidebarService);
  protected readonly icons = ICONS;
  private readonly now = toSignal(timer(0, 1000).pipe(map(() => Date.now())), { initialValue: Date.now() });
  protected readonly minutesLeft = computed(() => {
    const support = this.auth.support();
    return support ? Math.max(0, Math.ceil((Date.parse(support.expiresAt) - this.now()) / 60_000)) : 0;
  });

  protected readonly mobile = toSignal(
    inject(BreakpointObserver).observe('(width < 900px)').pipe(map((state) => state.matches)),
    { initialValue: false },
  );
  protected readonly drawerOpen = linkedSignal({ source: this.mobile, computation: () => false });
  protected readonly collapsed = computed(() => !this.mobile() && this.sidebar.isCollapsed());

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e) => e instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );
  protected readonly origin = computed(() => this.router.parseUrl(this.url()).root.children['primary']
    ?.segments.map((segment) => segment.path).join('/') ?? '');
  protected readonly pageLabel = computed(() => {
    this.url();
    let route = this.router.routerState.snapshot.root;
    while (route.firstChild) route = route.firstChild;
    return route.title?.split(' · ')[0] ?? this.current()?.label ?? '';
  });

  /** Módulos visibles: los que tienen «Ver» en al menos uno de sus permisos. */
  protected readonly modules = computed(() =>
    COMPANY_NAV.filter(
      (m) =>
        (!m.role || m.role === this.auth.workspace()?.role) && m.modules.some((p) => this.auth.can(p)) && !(m.hideIfCan && this.auth.can(m.hideIfCan)),
    ),
  );

  protected readonly current = computed<NavModule | null>(() => {
    const segment = this.url().split('?')[0].split('/')[2] ?? '';
    return this.modules().find((m) => m.path === segment) ?? null;
  });

  /** Pestañas de la sección actual, filtradas por permiso. Solo se muestran si hay dos o más. */
  protected readonly sections = computed(() => {
    if (/^app\/clientes\/(nuevo|[^/]+\/editar)$/.test(this.origin())) return [];
    const module = this.current();
    if (!module) return [];
    const visible = module.sections.filter((s) => this.auth.can(s.module ?? module.modules[0]));
    return visible.length > 1 ? visible : [];
  });

  constructor() {
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      takeUntilDestroyed(),
    ).subscribe(() => this.closeDrawer());
  }

  protected closeDrawer(): void {
    if (!this.drawerOpen()) return;
    this.drawerOpen.set(false);
    afterNextRender(() => this.header()?.focusNavigationToggle(), { injector: this.injector });
  }

  protected toggleRail(event: KeyboardEvent): void {
    if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey ||
      event.key.toLowerCase() !== 'b' || event.repeat || this.mobile()) return;
    if (event.target instanceof HTMLElement && event.target.closest('input, textarea, [contenteditable="true"]')) return;
    event.preventDefault();
    this.sidebar.toggle();
  }

  protected readonly extending = signal(false);
  protected readonly busy = signal(false);

  protected async extendSupport(reason: string, minutes: number): Promise<void> {
    if (reason.trim().length < 8) { this.toaster.show('Escribe un motivo de al menos 8 caracteres.', 'err'); return; }
    this.busy.set(true);
    try {
      await this.auth.extendSupport(reason.trim(), minutes);
      this.extending.set(false);
      this.toaster.show('Acceso de soporte ampliado y registrado.');
    } catch (error) {
      this.toaster.show((error as Error).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }

  protected async endSupport(): Promise<void> {
    try {
      await this.auth.endSupport();
      await this.router.navigateByUrl('/plataforma/historial');
      this.toaster.show('Sesión de soporte finalizada y registrada.');
    } catch (error) {
      this.toaster.show((error as Error).message, 'err');
    }
  }
}
