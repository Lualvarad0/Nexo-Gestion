import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon, LucideTriangleAlert } from '@lucide/angular';
import { WorkshopApi } from '../../../api/inventory/workshop-api';

/** Aviso de Inicio para administración y bodega: artículos bajo el mínimo y órdenes esperando repuesto. */
@Component({
  selector: 'nx-inventory-alert',
  imports: [RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  styles: ':host { display: block; margin-bottom: 16px; } :host:empty { display: none; }',
  template: `
    @if (text(); as t) {
      <div class="strip" data-tone="amber" role="status">
        <svg [lucideIcon]="alert" aria-hidden="true"></svg>
        <p>{{ t }}</p>
        <a class="btn btn-sm btn-secondary" routerLink="/app/inventario/repuestos">Ver inventario</a>
      </div>
    }
  `,
})
export class InventoryAlert {
  private readonly api = inject(WorkshopApi);
  protected readonly alert = LucideTriangleAlert.icon;
  private readonly summary = rxResource({ stream: () => this.api.summary() });
  protected readonly text = computed(() => {
    const s = this.summary.hasValue() ? this.summary.value() : null;
    if (!s || (!s.bajoMinimo && !s.ordenesEsperandoRepuesto.length)) return null;
    const parts: string[] = [];
    if (s.bajoMinimo) parts.push(`${s.bajoMinimo} ${s.bajoMinimo === 1 ? 'artículo del taller está' : 'artículos del taller están'} bajo el mínimo`);
    if (s.ordenesEsperandoRepuesto.length)
      parts.push(`${s.ordenesEsperandoRepuesto.length} ${s.ordenesEsperandoRepuesto.length === 1 ? 'orden espera' : 'órdenes esperan'} un repuesto`);
    return parts.join(' y ') + '.';
  });
}
