import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ICONS } from '../../shared/icons';
import { PageHeader } from '../../shared/ui';
import { PlatformStatusStrip } from './platform-status-strip';

@Component({
  selector: 'nx-platform-status-page',
  imports: [PageHeader, PlatformStatusStrip],
  styleUrl: './platform.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Estado del sistema" subtitle="Salud de los servicios de Nexo Gestión" [icon]="icons.grid" />
    <nx-platform-status-strip />
  `,
})
export class PlatformStatusPage {
  protected readonly icons = ICONS;
}
