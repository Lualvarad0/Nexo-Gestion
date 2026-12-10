import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ICONS } from '../../shared/icons';
import { PageHeader } from '../../shared/ui';

@Component({
  selector: 'nx-platform-status-page',
  imports: [PageHeader],
  styleUrl: './platform.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Estado del sistema" subtitle="Salud de los servicios de Nexo Gestión" [icon]="icons.grid" />
    <section class="pt-panel p-6">
      <h2 class="m-0 text-base">Comprobando los servicios</h2>
      <p class="muted mb-0 mt-2">La vista de disponibilidad está preparada; los indicadores reales se conectarán al endpoint de salud del sistema.</p>
    </section>
  `,
})
export class PlatformStatusPage {
  protected readonly icons = ICONS;
}
