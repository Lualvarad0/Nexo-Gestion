import { ResponsiveTable, MobileFilters } from '../../shared/responsive';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { MONTHS } from '../../shared/labels';
import { LoadError, Loading, PageHeader } from '../../shared/ui';
import { StockApi } from '../../api/stock';

@Component({
  selector: 'nx-outflows-page',
  imports: [ResponsiveTable, MobileFilters, PageHeader, Loading, LoadError, FormsModule, RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Lo que más sale" [subtitle]="'Salidas por producto · ' + months[month() - 1] + ' ' + year()" [icon]="icons.logout" />
    <div nxMobileFilters class="filters">
      <div class="field">
        <label for="om">Mes</label>
        <select id="om" class="input" [ngModel]="month()" (ngModelChange)="month.set(+$event)">
          @for (m of months; track m; let i = $index) {
            <option [value]="i + 1">{{ m }}</option>
          }
        </select>
      </div>
      <div class="field">
        <label for="oy">Año</label>
        <select id="oy" class="input" [ngModel]="year()" (ngModelChange)="year.set(+$event)">
          @for (y of years; track y) {
            <option [value]="y">{{ y }}</option>
          }
        </select>
      </div>
    </div>
    @if (rows.isLoading() && !rows.hasValue()) {
      <nx-loading />
    } @else if (rows.error()) {
      <nx-load-error message="No pudimos calcular las salidas." />
    } @else {
      <div class="table-wrap">
        <table nxResponsiveTable="Salidas" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="package">Producto</th><th data-rt="dato" class="num">Salidas del mes</th><th data-rt="dato" class="num">Mes anterior</th><th data-rt="dato">Variación</th><th data-rt="dato" class="num">Stock actual</th><th data-rt="dato" class="num">Cobertura</th><th data-rt="accion">Acción</th></tr></thead>
          <tbody>
            @for (r of rows.value(); track r.productId) {
              @let change = variation(r.outflow, r.previousOutflow);
              <tr>
                <td data-label="Producto"><a [routerLink]="['/app/inventario/catalogo', r.productId]"><b>{{ r.name }}</b></a></td>
                <td data-label="Salidas" class="num"><b>{{ r.outflow }}</b></td>
                <td data-label="Mes anterior" class="num">{{ r.previousOutflow }}</td>
                <td data-label="Variación">
                  @if (change !== null) {
                    <span class="badge" [class.tone-ok]="change >= 0" [class.tone-err]="change < 0">
                      <svg [lucideIcon]="change >= 0 ? icons.chevronRight : icons.chevronDown" aria-hidden="true"></svg>{{ change >= 0 ? 'Sube' : 'Baja' }} {{ abs(change) }} %
                    </span>
                  } @else {
                    <span class="small muted">Sin base</span>
                  }
                </td>
                <td data-label="Stock" class="num">{{ r.stock }}</td>
                <td data-label="Cobertura" class="num">{{ r.coverageDays }} días</td>
                <td data-label="Acción">
                  @if (r.coverageDays < 15 && auth.can('Inventory', 'Create')) {
                    <button class="btn btn-sm btn-secondary" (click)="replenish(r.productId)">Reponer</button>
                  } @else {
                    <span class="badge tone-ok"><svg [lucideIcon]="icons.ok" aria-hidden="true"></svg>Cubierto</span>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
      <p class="small muted">La cobertura estima cuántos días alcanza el stock actual al ritmo de salidas del último año.</p>
    }
  `,
})
export class OutflowsPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(StockApi);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly months = MONTHS;
  private readonly today = new Date();
  protected readonly years = [this.today.getFullYear(), this.today.getFullYear() - 1, this.today.getFullYear() - 2];
  protected readonly month = signal(this.today.getMonth() + 1);
  protected readonly year = signal(this.today.getFullYear());
  protected readonly rows = rxResource({ params: () => ({ y: this.year(), m: this.month() }), stream: ({ params }) => this.api.outflows(params.y, params.m) });

  protected variation(current: number, previous: number): number | null {
    return previous ? Math.round(((current - previous) / previous) * 100) : null;
  }

  protected abs(value: number): number {
    return Math.abs(value);
  }

  protected replenish(productId: string): void {
    void this.router.navigate(['/app/stock/ingreso'], { queryParams: { producto: productId } });
  }
}
