import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

const STORAGE_KEY = 'nexo.sidebar.collapsed';

@Injectable({ providedIn: 'root' })
export class SidebarService {
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly collapsed = signal(this.readPreference());
  readonly isCollapsed = this.collapsed.asReadonly();

  toggle(): void {
    this.collapsed.update((value) => !value);
    if (!this.browser) return;

    try {
      localStorage.setItem(STORAGE_KEY, String(this.collapsed()));
    } catch {
      // La sesión actual conserva el estado si el navegador bloquea el almacenamiento.
    }
  }

  private readPreference(): boolean {
    if (!this.browser) return false;

    try {
      return localStorage.getItem(STORAGE_KEY) === 'true';
    } catch {
      return false;
    }
  }
}
