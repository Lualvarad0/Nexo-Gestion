import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { LucideDynamicIcon } from '@lucide/angular';
import { ChangeDetectionStrategy, Component, computed, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '../../../core/auth/auth-store';
import { ICONS } from '../../../shared/icons';
import { SearchPalette } from './search-palette';
import { SupportLive } from '../../../features/support/support-live';

@Component({
  selector: 'nx-company-header',
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, LucideDynamicIcon, RouterLink, SearchPalette],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './company-header.html',
  styleUrls: ['../../shared/header.css', './company-header.css'],
  host: { '(document:keydown)': 'shortcut($event)' },
})
export class CompanyHeader {
  protected readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly support = inject(SupportLive);
  readonly sectionLabel = input('');
  readonly mobile = input(false);
  readonly drawerOpen = input(false);
  readonly openNavigation = output<void>();
  private readonly menuToggle = viewChild<ElementRef<HTMLButtonElement>>('menuToggle');

  focusNavigationToggle(): void {
    this.menuToggle()?.nativeElement.focus();
  }

  protected readonly searchOpen = signal(false);
  protected readonly canCreate = computed(() =>
    this.auth.can('Service', 'Create') || this.auth.can('Customers', 'Create') || this.auth.can('Visits', 'Create'),
  );
  protected readonly dateLabel = computed(() => {
    const date = new Intl.DateTimeFormat('es-EC', {
      weekday: 'short', day: 'numeric', month: 'short',
      timeZone: this.auth.workspace()?.timeZone || 'America/Guayaquil',
    });
    const parts = date.formatToParts(new Date());
    const value = (type: string) => parts.find((part) => part.type === type)?.value.replaceAll('.', '') ?? '';
    const weekday = value('weekday');
    return `${weekday.charAt(0).toUpperCase()}${weekday.slice(1)} ${value('day')} ${value('month')}`;
  });

  protected shortcut(event: KeyboardEvent): void {
    if (event.isComposing || event.repeat || event.altKey || this.drawerOpen()) return;
    const key = event.key.toLowerCase();
    if (key === 'k' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      this.searchOpen.set(true);
      return;
    }
    if (key === '/' && !event.ctrlKey && !event.metaKey &&
      !document.querySelector('[aria-modal="true"], [role="menu"]') &&
      !(event.target instanceof HTMLElement && event.target.closest('input, textarea, select, [contenteditable]'))) {
      event.preventDefault();
      this.searchOpen.set(true);
      return;
    }
    if (key !== 'n' || event.ctrlKey || event.metaKey || event.shiftKey || !this.auth.can('Service', 'Create')) return;
    if (this.searchOpen() || document.querySelector('[aria-modal="true"], [role="menu"]') ||
      (event.target instanceof HTMLElement && event.target.closest('input, textarea, select, [contenteditable]'))) return;
    event.preventDefault();
    void this.router.navigateByUrl('/app/servicio-tecnico/recepcion');
  }
}
