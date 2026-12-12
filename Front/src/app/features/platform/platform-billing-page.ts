import { ChangeDetectionStrategy, Component } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { PageHeader } from '../../shared/ui';

@Component({
  selector: 'nx-platform-billing-page',
  imports: [LucideDynamicIcon, PageHeader],
  styleUrls: ['./platform.css', './platform-panels.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Facturación" subtitle="Facturas y cobros de los planes de plataforma" [icon]="icons.receipt" />
    <section class="pt-panel flex min-h-56 flex-col items-center justify-center p-8 text-center">
      <span class="pt-ico"><svg [lucideIcon]="icons.receipt" aria-hidden="true"></svg></span>
      <h2 class="mb-1 mt-4 text-base">Próximamente</h2>
      <p class="muted m-0 max-w-md">La gestión de facturación estará disponible cuando se conecte el proveedor de pagos.</p>
    </section>
  `,
})
export class PlatformBillingPage {
  protected readonly icons = ICONS;
}
