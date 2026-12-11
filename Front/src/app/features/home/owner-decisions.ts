import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon, LucideGavel } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { PurchasingApi } from '../../api/purchasing';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { Toaster } from '../../shared/ui';

interface Decision {
  kind: 'quote' | 'pickup' | 'stock' | 'plan';
  id: string;
  title: string;
  detail: string;
  quantity: number | null;
  locationId: string | null;
  supplierId: string | null;
}

const ACTIONS = {
  quote: { icon: ICONS.phone, tone: 'amber' },
  pickup: { icon: ICONS.inbox, tone: 'red' },
  stock: { icon: ICONS.package, tone: 'amber' },
  plan: { icon: ICONS.users, tone: 'violet' },
};

@Component({
  selector: 'nx-owner-decisions',
  imports: [LucideDynamicIcon, RouterLink],
  template: `
    <section class="card" aria-labelledby="owner-decisions-title">
      <header>
        <span class="symbol" data-tone="red"><svg [lucideIcon]="gavel" aria-hidden="true"></svg></span>
        <h2 id="owner-decisions-title">Necesita tu decisión</h2>
        @if (decisions.hasValue()) { <span class="small muted">{{ decisions.value().length }}</span> }
      </header>
      @if (decisions.hasValue()) {
        <ul>
          @for (row of decisions.value(); track row.kind + row.id) {
            <li>
              <span class="symbol" [attr.data-tone]="actions[row.kind].tone">
                <svg [lucideIcon]="actions[row.kind].icon" aria-hidden="true"></svg>
              </span>
              <span class="description"><strong>{{ row.title }}</strong><small>{{ row.detail }}</small></span>
              @switch (row.kind) {
                @case ('quote') {
                  <a class="btn btn-secondary btn-sm" [routerLink]="['/app/servicio/ordenes', row.id]" [queryParams]="{ llamar: true }">Llamar</a>
                }
                @case ('pickup') {
                  <a class="btn btn-secondary btn-sm" [routerLink]="['/app/servicio/ordenes', row.id]">Ver</a>
                }
                @case ('stock') {
                  <button class="btn btn-secondary btn-sm" type="button" [disabled]="busy()" (click)="order(row)">Pedir</button>
                }
                @case ('plan') {
                  <a class="btn btn-secondary btn-sm" routerLink="/app/soporte"
                    [queryParams]="{ nuevo: true, tipoReporte: 'Consulta', asunto: 'Ampliar el cupo de usuarios' }">Ampliar</a>
                }
              }
            </li>
          } @empty { <li>Nada por decidir hoy ✓</li> }
        </ul>
      } @else if (decisions.isLoading()) {
        <p role="status">Cargando decisiones…</p>
      } @else if (decisions.error()) {
        <p role="alert">No pudimos cargar las decisiones.
          <button type="button" class="btn btn-secondary btn-sm" (click)="decisions.reload()">Reintentar</button>
        </p>
      }
    </section>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    section { height: 100%; border-radius: 12px; }
    header { display: flex; align-items: center; gap: 10px; padding: 12px 16px; border-bottom: 1px solid var(--color-line); }
    h2 { margin: 0; font-size: 15px; font-weight: 600; }
    ul { max-height: 300px; overflow-y: auto; scrollbar-width: thin; margin: 0; padding: 6px 8px; list-style: none; }
    li { display: flex; align-items: center; gap: 8px; padding: 9px 8px; }
    li + li { border-top: 1px solid var(--color-line); }
    .symbol { display: grid; place-items: center; flex: none; width: 30px; height: 30px; border-radius: 8px; background: var(--tone-bg); color: var(--tone-solid); }
    .symbol svg { width: 16px; height: 16px; }
    .description { flex: 1; min-width: 0; overflow-wrap: anywhere; line-height: 1.35; }
    strong, small { display: block; }
    strong { font-size: 13px; font-weight: 600; }
    small { color: var(--color-ink-2); font-size: 12px; }
    a, button { flex: none; }
    p { margin: 12px 16px; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OwnerDecisions {
  private readonly auth = inject(AuthStore);
  private readonly http = inject(HttpClient);
  private readonly purchasing = inject(PurchasingApi);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  readonly branch = input.required<string>();
  protected readonly busy = signal(false);
  protected readonly gavel = LucideGavel.icon;
  protected readonly actions = ACTIONS;
  protected readonly decisions = rxResource({
    params: () => ({ company: this.auth.workspace()?.id, branch: this.branch() }),
    stream: ({ params }) => this.http.get<Decision[]>('/api/inicio/propietario/decisiones', {
      params: params.branch ? { sucursalId: params.branch } : {},
    }),
  });

  protected async order(row: Decision): Promise<void> {
    if (this.busy() || row.quantity === null) return;
    if (!row.locationId || !row.supplierId) {
      await this.router.navigate(['/app/compras/ordenes'], {
        queryParams: { nueva: row.supplierId ?? '1', producto: row.id, cantidad: row.quantity, sucursalId: this.branch() || null },
      });
      return;
    }

    this.busy.set(true);
    try {
      const draft = await firstValueFrom(this.purchasing.createOrder({
        supplierId: row.supplierId, locationId: row.locationId, expectedOn: null,
        notes: 'Reposición por stock bajo', send: false,
        lines: [{ productId: row.id, quantity: row.quantity, unitCost: null }],
      }));
      this.toaster.show('Orden guardada como borrador.');
      await this.router.navigate(['/app/compras/ordenes'], { queryParams: { borrador: draft } });
    } catch {
      this.toaster.show('No pudimos guardar el borrador.', 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
