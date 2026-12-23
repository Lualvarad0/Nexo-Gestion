import { timer } from 'rxjs';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { Api } from '../../api/core';
import { FieldVisitsApi } from '../../api/visits/field-visits-api';
import { Injectable, inject } from '@angular/core';
import { AuthStore } from '../../core/auth/auth-store';
import { SupportLive } from '../../features/support/support-live';
interface PendingList {
  team: boolean; total: number; late: number;
  items: { key: string; upcoming: boolean; filter: string | null; units: number; decision: string | null; kind: string; code: string; title: string; reason: string; overdue: boolean;
    route: string; date: string; visitId: string | null }[];
}

@Injectable({ providedIn: 'root' })
export class PendingStore {
  private readonly auth = inject(AuthStore);
  private readonly support = inject(SupportLive);
  private readonly api = inject(Api);
  private readonly visits = inject(FieldVisitsApi);
  private readonly tick = toSignal(timer(60000, 60000));
  readonly pending = rxResource({
    params: () => this.auth.workspace() && !this.auth.support()
      ? { workspace: this.auth.workspace(), user: this.auth.user()?.id, revision: this.visits.revision(), live: this.support.pendingVersion(), tick: this.tick() } : undefined,
    stream: () => this.api.get<PendingList>('/profile/pendientes'),
  });
  count(kind: string) {
    return this.pending.hasValue() ? this.pending.value().items.reduce((sum, item) => sum + (item.kind === kind ? item.units : 0), 0) : 0;
  }
}
