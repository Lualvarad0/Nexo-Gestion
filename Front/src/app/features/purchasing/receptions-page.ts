import { ResponsiveTable } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ICONS } from '../../shared/icons';
import { EmptyState, LoadError, Loading, PageHeader } from '../../shared/ui';
import { PurchasingApi } from '../../api/purchasing';

@Component({
  selector: 'nx-receptions-page',
  imports: [ResponsiveTable, PageHeader, EmptyState, Loading, LoadError, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Recepciones" subtitle="Mercadería recibida de proveedores; cada recepción sumó stock en su ubicación" [icon]="icons.inbox" />
    @if (receptions.isLoading() && !receptions.hasValue()) {
      <nx-loading />
    } @else if (receptions.error()) {
      <nx-load-error message="No pudimos cargar las recepciones." />
    } @else if (receptions.value()?.length) {
      <div class="table-wrap">
        <table nxResponsiveTable="Recepciones" class="data stack">
          <thead><tr><th data-rt="titulo" data-rt-icon="receipt">Recepción</th><th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="secundario">Orden</th><th data-rt="dato" data-rt-icon="user">Proveedor</th><th data-rt="dato" data-rt-icon="pin">Ubicación</th><th data-rt="dato">Productos</th><th data-rt="dato">Documento</th><th data-rt="dato">Recibió</th></tr></thead>
          <tbody>
            @for (r of receptions.value(); track r.id) {
              <tr>
                <td data-label="Recepción" class="mono"><b>{{ r.code }}</b></td>
                <td data-label="Fecha" class="whitespace-nowrap">{{ r.receivedAt | date: 'dd/MM/yyyy HH:mm' }}</td>
                <td data-label="Orden" class="mono">{{ r.order }}</td>
                <td data-label="Proveedor">{{ r.supplier }}</td>
                <td data-label="Ubicación">{{ r.location }}</td>
                <td data-label="Productos">
                  <ul class="m-0 list-none p-0">
                    @for (l of r.lines; track $index) {
                      <li>{{ l.quantity }} × {{ l.name }}
                        @if (l.serials.length) {
                          <span class="small muted mono block">{{ l.serials.join(', ') }}</span>
                        }
                      </li>
                    }
                  </ul>
                </td>
                <td data-label="Documento">{{ r.document ?? '—' }}</td>
                <td data-label="Recibió">{{ r.by }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card"><nx-empty [icon]="icons.inbox" title="Aún no hay recepciones" text="Se registran desde una orden de compra enviada." /></div>
    }
  `,
})
export class ReceptionsPage {
  private readonly api = inject(PurchasingApi);
  protected readonly icons = ICONS;
  protected readonly receptions = rxResource({ stream: () => this.api.receptions() });
}
