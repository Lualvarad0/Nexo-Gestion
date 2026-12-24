import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { DatePipe, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, HostListener, PLATFORM_ID, inject, signal, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { PlatformAlerts } from '../../../core/platform-alerts';
import { SupportLive } from '../../../features/support/support-live';
import { ICONS } from '../../../shared/icons';

@Component({
  selector: 'nx-platform-header',
  imports: [DatePipe, CdkMenu, CdkMenuItem, CdkMenuTrigger, LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-header.html',
  styleUrls: ['../../shared/header.css', './platform-header.css'],
})
export class PlatformHeader {
  private readonly router = inject(Router);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('searchInput');
  protected readonly icons = ICONS;
  protected readonly support = inject(SupportLive);
  protected readonly alerts = inject(PlatformAlerts);
  protected readonly query = signal('');
  protected readonly environment = this.resolveEnvironment();

  constructor() {
    if (!this.browser) return;
    const timer = window.setInterval(() => this.alerts.refresh(), 120_000);
    inject(DestroyRef).onDestroy(() => window.clearInterval(timer));
  }

  @HostListener('window:keydown', ['$event'])
  protected onGlobalShortcut(event: KeyboardEvent): void {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      this.searchInput()?.nativeElement.focus();
    } else if ((event.ctrlKey || event.metaKey) && event.key === ',' && !document.querySelector('[aria-modal=true]')) {
      event.preventDefault();
      void this.router.navigateByUrl('/plataforma/configuracion');
    }
  }

  protected search(value: string): void {
    const term = value.trim();
    if (!term) return;
    if (/^TK-\d+/i.test(term)) void this.router.navigate(['/admin/soporte'], { queryParams: { q: term } });
    else if (/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(term)) void this.router.navigate(['/plataforma/usuarios'], { queryParams: { buscar: term } });
    else void this.router.navigate(['/plataforma/empresas'], { queryParams: { buscar: term } });
  }

  private resolveEnvironment(): { label: string; tone: 'green' | 'amber' | 'gray' } {
    if (!this.browser) return { label: 'Desarrollo', tone: 'gray' };
    const host = window.location.hostname.toLowerCase();
    if (host === 'localhost' || host === '127.0.0.1') return { label: 'Desarrollo', tone: 'gray' };
    if (host.endsWith('.vercel.app')) return { label: 'Pruebas', tone: 'amber' };
    return { label: 'Producción', tone: 'green' };
  }
}
