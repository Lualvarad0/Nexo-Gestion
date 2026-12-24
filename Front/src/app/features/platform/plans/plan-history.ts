import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { PlatformApi } from '../../../api/platform';
import type { CompanyItem } from '../../../interfaces/platform';
import { Modal } from '../../../shared/modal';
import { LoadError, Loading } from '../../../shared/ui';

/** Los cambios de plan de una empresa, tal como quedaron en Auditoría. */
@Component({
  selector: 'nx-plan-history',
  imports: [DatePipe, LoadError, Loading, Modal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './plan-form.css',
  template: `
    <nx-modal [title]="'Historial del plan de ' + company().name" (closed)="closed.emit()">
      @if (rows.error()) { <nx-load-error message="No pudimos cargar el historial."><button type="button" class="btn btn-secondary" (click)="rows.reload()">Reintentar</button></nx-load-error> }
      @else if (rows.value(); as list) {
        <ol>
          @for (r of list; track r.at) {
            <li><b>{{ r.description }}</b>
              @for (c of r.changes; track c.field) { <span>{{ c.field }}: {{ c.before ? c.before + ' → ' : '' }}{{ c.after || 'ninguno' }}</span> }
              @if (r.reason) { <span>Motivo: {{ r.reason }}</span> }
              <span>{{ r.at | date: 'dd/MM/yyyy HH:mm' }} · {{ r.by }}</span></li>
          }
        </ol>
        @if (!list.length) { <p class="none">Esta empresa no tiene cambios de plan registrados.</p> }
      } @else { <nx-loading /> }
      <button footer type="button" class="btn btn-secondary" (click)="closed.emit()">Cerrar</button>
    </nx-modal>
  `,
})
export class PlanHistory {
  private readonly api = inject(PlatformApi);
  readonly company = input.required<CompanyItem>();
  readonly closed = output<void>();
  protected readonly rows = rxResource({ params: () => this.company().id, stream: ({ params }) => this.api.planHistory(params) });
}
