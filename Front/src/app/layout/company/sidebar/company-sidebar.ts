import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import type { ConnectedPosition } from '@angular/cdk/overlay';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { LucideDynamicIcon, LucideSun } from '@lucide/angular';
import { CompanyLogo } from '../../shared/brand';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { AuthStore } from '../../../core/auth/auth-store';
import { SupportSession } from '../../../core/auth/support-session';
import { ProfileWorkPreferences } from '../../../core/auth/work-preferences';
import { IfRole } from '../../../core/auth/if-role';
import { canManageTechnicalSettings } from '../../../core/auth/guards';
import type { NavModule } from '../../../core/navigation';
import { ICONS } from '../../../shared/icons';
import { FirstStepsStore } from '../../../features/home/first-steps';
import { Toaster } from '../../../shared/ui';
import { CompleteRows } from '../../../shared/ui/complete-rows';
import { PendingStore } from '../pending-store';
import { SidebarData } from './sidebar-data';
import { SupportLive } from '../../../features/support/support-live';

const GROUPS = [
  { label: '', routes: ['inicio'] },
  { label: 'Clientes y ventas', routes: ['clientes', 'clientes-servicio', 'ventas'] },
  { label: 'Taller', routes: ['servicio', 'visitas', 'calendario'] },
  { label: 'Inventario', routes: ['stock', 'inventario', 'compras'] },
  { label: 'Negocio', routes: ['reportes', 'equipo'] },
];

@Component({
  selector: 'nx-company-sidebar',
  imports: [
    CdkMenu,
    CdkMenuItem,
    CdkMenuTrigger,
    RouterLink,
    RouterLinkActive,
    LucideDynamicIcon,
    CompanyLogo,
    CompleteRows,
    IfRole,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './company-sidebar.html',
  styleUrl: './company-sidebar.css',
  host: { '(document:keydown)': 'accountShortcut($event)' },
})
export class CompanySidebar {
  protected readonly auth = inject(AuthStore);
  protected readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  private readonly dialogs = inject(ConfirmDialogService);
  protected readonly technical = computed(() => {
    const role = this.auth.workspace()?.role;
    return role === 'Technician' || role === 'FieldStaff';
  });
  protected readonly accountRole = computed(() => {
    const ws = this.auth.workspace();
    return ws?.role === 'CompanyOwner' ? 'Propietario' : ws?.roleName;
  });
  protected readonly companyAdmin = computed(() => canManageTechnicalSettings(this.auth));
  protected readonly administratorRoles = ['CompanyOwner', 'CompanyAdmin'] as const;
  protected readonly accountPosition = computed<ConnectedPosition[]>(() => this.collapsed()
    ? [{ originX: 'end', originY: 'bottom', overlayX: 'start', overlayY: 'bottom', offsetX: 8 }]
    : [{ originX: 'start', originY: 'top', overlayX: 'start', overlayY: 'bottom', offsetY: -6 }]);
  protected readonly data = inject(SidebarData);
  private readonly work = inject(ProfileWorkPreferences);
  protected readonly showRecents = computed(() => this.work.read(this.auth.user()?.id)?.recents ?? true);
  protected readonly support = inject(SupportLive);
  private readonly supportSession = inject(SupportSession);
  protected readonly firstSteps = inject(FirstStepsStore);
  protected readonly sun = LucideSun.icon;
  readonly modules = input.required<NavModule[]>();
  readonly collapsed = input(false);
  readonly mobile = input(false);
  readonly origin = input('');
  readonly toggleRequested = output<void>();
  readonly closeRequested = output<void>();
  protected readonly switching = signal(false);
  protected readonly moreNavigation = signal(false);
  private readonly navigation = viewChild.required<ElementRef<HTMLElement>>('navigation');
  private readonly navigationContent = viewChild.required<ElementRef<HTMLElement>>('navigationContent');

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const observer = new ResizeObserver(() => this.updateNavigationShadow());
      observer.observe(this.navigation().nativeElement);
      observer.observe(this.navigationContent().nativeElement);
      destroy.onDestroy(() => observer.disconnect());
      this.updateNavigationShadow();
    });
  }

  protected updateNavigationShadow(): void {
    const nav = this.navigation().nativeElement;
    this.moreNavigation.set(nav.scrollHeight - nav.scrollTop - nav.clientHeight > 1);
  }

  protected readonly groups = computed(() => GROUPS.map(({ label, routes }) => ({
    label,
    items: routes.flatMap(route => this.modules().filter(module => module.path === route)),
  })).filter(group => group.items.length > 0));

  protected readonly workspaceLocation = computed(() => {
    const ws = this.auth.workspace();
    if (!ws || ws.branchCount === undefined) return ws?.city ?? '';
    const branches = ws.branchCount === 1 ? '1 sucursal' : ws.branchCount + ' sucursales';
    return [ws.city, branches].filter(Boolean).join(' · ');
  });

  protected onLinkClick(event: MouseEvent): void {
    if (this.mobile() && !event.ctrlKey && !event.metaKey && !event.altKey && !event.shiftKey) {
      this.closeRequested.emit();
    }
  }

  private readonly reminders = inject(PendingStore);
  protected count(route: string): number | undefined {
    if (route === 'servicio') return this.reminders.count('order');
    if (route === 'visitas') return this.reminders.count('visit');
    if (route === 'inventario') return this.reminders.count('tool');
    if (route === 'stock') return this.data.lowStock();
    return undefined;
  }

  protected accountShortcut(event: KeyboardEvent): void {
    if (event.key !== '?' || event.repeat || event.ctrlKey || event.metaKey || event.altKey ||
      document.querySelector('[aria-modal="true"], [role="menu"]') ||
      (event.target instanceof HTMLElement && event.target.closest('input, textarea, select, [contenteditable]'))) return;
    event.preventDefault();
    void this.shortcuts();
  }

  protected shortcuts(): Promise<void> {
    return this.dialogs.alert({ title: 'Atajos de teclado', tone: 'info',
      message: 'Ctrl+K / ⌘K o /: búsqueda global · N: registrar equipo · Ctrl+B / ⌘B: ajustar el menú · ?: ver atajos' });
  }

  protected async logout(): Promise<void> {
    // En soporte solo se cierra el acceso a la empresa, con la misma confirmación que la franja.
    if (this.auth.support()) {
      this.closeRequested.emit();
      this.supportSession.leaving.set(true);
      return;
    }
    await this.auth.logout();
    await this.router.navigateByUrl('/ingresar', { replaceUrl: true });
  }

  protected async switchTo(companyId: string): Promise<void> {
    if (companyId === this.auth.workspace()?.id) return;
    this.switching.set(true);
    try {
      const session = await this.auth.switchCompany(companyId);
      await this.router.navigateByUrl('/app/inicio', { onSameUrlNavigation: 'reload' });
      this.toaster.show(`Ahora trabajas en ${session.workspace?.name}.`);
    } catch (error) {
      this.toaster.show((error as Error).message, 'err');
    } finally {
      this.switching.set(false);
    }
  }
}
