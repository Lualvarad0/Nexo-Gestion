import { PendingStore } from '../pending-store';
import { Api } from '../../../api/core';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { LucideDynamicIcon } from '@lucide/angular';
import { ChangeDetectionStrategy, Component, computed, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '../../../core/auth/auth-store';
import { PushDevice } from '../../../core/push-device';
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
  private readonly api = inject(Api);
  protected readonly pending = inject(PendingStore).pending;
  protected readonly sections = computed(() => {
    if (!this.pending.hasValue()) return [];
    const { items, team } = this.pending.value();
    return [
      { name: 'Necesita tu decisión', tone: 'decision', rows: items.filter(i => team && i.decision) },
      { name: 'Vencidos', tone: 'late', rows: items.filter(i => !i.decision && i.overdue) },
      { name: 'Hoy', tone: 'today', rows: items.filter(i => !i.decision && !i.overdue && !i.upcoming) },
      { name: 'Esta semana', tone: 'week', rows: items.filter(i => !i.decision && i.upcoming) },
    ].filter(section => section.rows.length);
  });

  protected readonly count = computed(() =>
    (this.pending.hasValue() ? this.pending.value().total : 0) + this.support.unread());

  protected readonly push = inject(PushDevice);

  protected readonly failed = signal(false);
  protected dismiss(key: string, action: 'visto' | 'posponer') {
    this.failed.set(false);
    this.api.post<void>('/profile/pendientes/' + key + '/' + action).subscribe({
      next: () => this.pending.reload(), error: () => { this.failed.set(true); this.pending.reload(); },
    });
  }

  readonly sectionLabel = input('');
  readonly mobile = input(false);
  readonly drawerOpen = input(false);
  readonly openNavigation = output<void>();
  private readonly menuToggle = viewChild<ElementRef<HTMLButtonElement>>('menuToggle');

  focusNavigationToggle(): void {
    this.menuToggle()?.nativeElement.focus();
  }

  protected readonly searchOpen = signal(false);
  private readonly palette = viewChild(SearchPalette);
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

  /** Si se pide justo al cerrarse, el buscador anterior aún está en la página: se vuelve a abrir ese mismo. */
  protected openSearch(): void {
    this.searchOpen.set(true);
    this.palette()?.open();
  }

  protected shortcut(event: KeyboardEvent): void {
    if (event.isComposing || event.repeat || event.altKey || this.drawerOpen()) return;
    const key = event.key.toLowerCase();
    if (key === 'k' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      this.openSearch();
      return;
    }
    if (key === '/' && !event.ctrlKey && !event.metaKey &&
      !document.querySelector('[aria-modal="true"], [role="menu"]') &&
      !(event.target instanceof HTMLElement && event.target.closest('input, textarea, select, [contenteditable]'))) {
      event.preventDefault();
      this.openSearch();
      return;
    }
    if (key !== 'n' || event.ctrlKey || event.metaKey || event.shiftKey || !this.auth.can('Service', 'Create')) return;
    if (this.searchOpen() || document.querySelector('[aria-modal="true"], [role="menu"]') ||
      (event.target instanceof HTMLElement && event.target.closest('input, textarea, select, [contenteditable]'))) return;
    event.preventDefault();
    void this.router.navigateByUrl('/app/servicio-tecnico/recepcion');
  }
}
