import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { PURCHASE_STATUS } from '../../shared/labels';
import { Kpi, LoadError, Loading, PageHeader } from '../../shared/ui';
import type { PurchaseStatus } from '../../interfaces/purchasing';
import { PurchasingApi } from '../../api/purchasing';

@Component({
  selector: 'nx-purchasing-summary-page',
  imports: [PageHeader, Kpi, Loading, LoadError, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Resumen de compras" subtitle="Órdenes abiertas, recepciones y pedidos por entregar" [icon]="icons.truck">
      @if (auth.can('Purchases', 'Create')) {
        <a class="btn btn-primary" routerLink="/app/compras/ordenes" [queryParams]="{ nueva: 1 }"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Nueva orden de compra</a>
      }
    </nx-page-header>
    <div class="filters">
      <div class="field">
        <label for="ps">Proveedor</label>
        <select id="ps" class="input" [ngModel]="supplierId()" (ngModelChange)="supplierId.set($event)">
          <option value="">Todos</option>
          @for (s of suppliers.value(); track s.id) {
            <option [value]="s.id">{{ s.name }}</option>
          }
        </select>
      </div>
    </div>
    @if (summary.isLoading() && !summary.hasValue()) {
      <nx-loading />
    } @else if (summary.error()) {
      <nx-load-error message="No pudimos cargar el resumen de compras." />
    } @else if (summary.value(); as s) {
      <div class="mb-4 grid grid-cols-4 gap-4 max-xl:grid-cols-2">
        <a class="kpi" routerLink="/app/compras/ordenes"><nx-kpi label="Órdenes abiertas" [value]="s.openOrders" [icon]="icons.file" [hint]="(s.pendingValue | currency: 'USD' : 'symbol' : '1.0-0') + ' por recibir'" /></a>
        <div class="kpi"><nx-kpi label="Comprado este mes" [value]="(s.purchasedThisMonth | currency: 'USD' : 'symbol' : '1.0-0') ?? ''" [icon]="icons.package" hint="Órdenes creadas este mes" /></div>
        <a class="kpi" routerLink="/app/compras/recepciones"><nx-kpi label="Recepciones registradas" [value]="s.receptions" [icon]="icons.inbox" hint="Ver recepciones" /></a>
        <a class="kpi" routerLink="/app/compras/pedidos"><nx-kpi label="Pedidos de clientes abiertos" [value]="s.customerOrders" [icon]="icons.clipboard" [hint]="s.unitsToDeliver + ' unidades por entregar'" /></a>
      </div>
      <div class="grid grid-cols-2 gap-4 max-lg:grid-cols-1">
        <section class="card">
          <div class="card-hd"><h3>Órdenes por estado</h3></div>
          <div class="card-bd">
            @for (v of s.byStatus; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,180px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ statusLabel(v.name) }}</span><div class="bar"><i [style.width.%]="(v.value / maxStatus()) * 100"></i></div><b class="num">{{ v.value }}</b>
              </div>
            } @empty {
              <p class="muted m-0">Sin órdenes registradas.</p>
            }
          </div>
        </section>
        <section class="card">
          <div class="card-hd"><h3>Compras por proveedor</h3></div>
          <div class="card-bd">
            @for (v of s.bySupplier; track v.name) {
              <div class="mb-2.5 grid grid-cols-[minmax(0,180px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]">
                <span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="(v.value / maxSupplier()) * 100"></i></div><b class="num">{{ v.value | currency: 'USD' : 'symbol' : '1.0-0' }}</b>
              </div>
            } @empty {
              <p class="muted m-0">Sin compras registradas.</p>
            }
          </div>
        </section>
      </div>
    }
  `,
})
export class PurchasingSummaryPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(PurchasingApi);
  protected readonly icons = ICONS;
  protected readonly supplierId = signal('');
  protected readonly suppliers = rxResource({ stream: () => this.api.suppliers() });
  protected readonly summary = rxResource({ params: () => this.supplierId(), stream: ({ params }) => this.api.summary(params || undefined) });
  protected readonly maxStatus = computed(() => Math.max(1, ...(this.summary.value()?.byStatus.map((v) => v.value) ?? [1])));
  protected readonly maxSupplier = computed(() => Math.max(1, ...(this.summary.value()?.bySupplier.map((v) => v.value) ?? [1])));

  protected statusLabel(key: string): string {
    return PURCHASE_STATUS[key as PurchaseStatus]?.label ?? key;
  }
}
