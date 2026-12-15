import { firstValueFrom } from 'rxjs';
import { PendingStore } from '../pending-store';
import { Api } from '../../../api/core';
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

  protected readonly pushAvailable = typeof navigator !== 'undefined' && 'serviceWorker' in navigator && 'PushManager' in window;
  protected readonly pushBusy = signal(false);
  protected readonly pushMessage = signal('');
  private readonly pushRevision = signal(0);
  private readonly pushId = computed(() => 'nexo.push.' + this.auth.workspace()?.id + '.' + this.auth.user()?.id);
  protected readonly subscribed = computed(() => {
    this.pushRevision();
    return this.pushAvailable && localStorage.getItem(this.pushId()) === 'yes';
  });

  protected async togglePush() {
    if (this.pushBusy()) return;
    this.pushBusy.set(true);
    this.pushMessage.set('');
    try {
      if (this.subscribed()) {
        await firstValueFrom(this.api.post('/profile/push', { endpoint: null }));
        const sw = await navigator.serviceWorker.getRegistration('/pending/' + this.pushId() + '/');
        await (await sw?.pushManager.getSubscription())?.unsubscribe();
        localStorage.removeItem(this.pushId());
      } else {
        if (await Notification.requestPermission() !== 'granted') {
          this.pushMessage.set('Permite las notificaciones en el navegador para activarlas.');
          return;
        }
        const { key } = await firstValueFrom(this.api.get<{ key: string | null }>('/profile/push'));
        if (!key) { this.pushMessage.set('Web Push no está configurado en este entorno.'); return; }
        const sw = await navigator.serviceWorker.register('/pending-sw.js', { scope: '/pending/' + this.pushId() + '/' });
        const worker = sw.installing ?? sw.waiting;
        if (!sw.active && worker) await new Promise<void>((resolve, reject) => {
          worker.addEventListener('statechange', () => {
            if (worker.state === 'activated') resolve();
            if (worker.state === 'redundant') reject();
          });
        });
        const sub = await sw.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
        await firstValueFrom(this.api.post('/profile/push', { endpoint: sub.endpoint }));
        localStorage.setItem(this.pushId(), 'yes');
      }
      this.pushRevision.update(n => n + 1);
    } catch {
      this.pushMessage.set('No se pudo actualizar Web Push. Revisa el permiso y la conexión.');
    } finally { this.pushBusy.set(false); }
  }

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
