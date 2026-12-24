import { Injectable, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { Api } from '../api/core';

export interface PlatformAlert { id: string; topic: string; title: string; detail: string | null; path: string | null; createdAt: string; read: boolean }

/** Avisos de la campana del superadministrador. */
@Injectable({ providedIn: 'root' })
export class PlatformAlerts {
  private readonly api = inject(Api);
  private readonly loaded = rxResource({ stream: () => this.api.get<{ unread: number; items: PlatformAlert[] }>('/platform/alerts') });
  private readonly last = signal<PlatformAlert[]>([]);
  readonly items = computed(() => (this.loaded.hasValue() ? this.loaded.value().items : this.last()));
  readonly unread = computed(() => (this.loaded.hasValue() ? this.loaded.value().unread : 0));

  refresh(): void { if (!document.hidden) this.loaded.reload(); }

  async markRead(): Promise<void> {
    if (!this.unread()) return;
    await firstValueFrom(this.api.post('/platform/alerts/read', {}), { defaultValue: undefined }).catch(() => undefined);
    this.last.set(this.items());
    this.loaded.reload();
  }
}
