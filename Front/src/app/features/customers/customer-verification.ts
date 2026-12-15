import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { HttpClient } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { switchMap, timer } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { checkDocument, inferDocument, type DocumentCheck, type IdentificationType } from './identification';

interface Verification extends DocumentCheck {
  duplicados: { id: string; nombre: string; ordenes: number; identificacion: boolean; celular: boolean }[];
}

@Component({
  selector: 'nx-customer-verification',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    :host { display:contents }
    .result { grid-column:1/-1; margin:0; font-size:13px; color:var(--color-err) }
    .warning { color:#92400e; background:#fffbeb; border-radius:10px; padding:10px 12px }
    a { font-weight:600; color:var(--color-brand); margin-left:6px }
  `],
  template: `
    @if (number().trim() && local().mensaje) {
      <p class="result" [class.warning]="local().advertencia" role="status">{{ local().mensaje }}</p>
    }
    @if (lookup.error()) {
      <p class="result" role="alert">No pudimos consultar duplicados. <button type="button" (click)="lookup.reload()">Reintentar</button></p>
    } @else if (lookup.hasValue()) {
      @for (match of lookup.value().duplicados; track match.id) {
        <p class="result warning" role="status">
          Ya existe {{ match.nombre }} con {{ match.identificacion ? (kind() === 'Cedula' ? 'esta cédula' : 'esta identificación') : 'este celular' }}
          · {{ match.ordenes }} {{ match.ordenes === 1 ? 'orden' : 'órdenes' }}
          <a [routerLink]="[directory(), match.id]">Abrir cliente</a>
        </p>
      }
    }
  `,
})
export class CustomerVerification {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthStore);
  readonly number = input.required<string>();
  readonly mobile = input<string | null>('');
  readonly exclude = input<string>();
  readonly type = input<IdentificationType>();
  protected readonly directory = computed(() => this.auth.workspace()?.role === 'Technician'
    ? '/app/clientes-servicio' : '/app/clientes/directorio');
  protected readonly kind = computed(() => this.type() ?? inferDocument(this.number().trim()));
  readonly local = computed(() => checkDocument(this.kind(), this.number()));
  protected readonly lookup = rxResource({
    params: () => {
      const numero = this.number().trim();
      const celular = this.mobile()?.trim() ?? '';
      const excluir = this.exclude();
      if ((!numero || (numero.length < 10 && this.kind() !== 'Pasaporte' && this.kind() !== 'Exterior')) && celular.replace(/\D/g, '').length < 9) return undefined;
      return { tipo: this.kind(), numero, celular, ...(excluir ? { excluir } : {}) };
    },
    stream: ({ params }) => timer(350).pipe(switchMap(() =>
      this.http.get<Verification>('/api/clientes/verificar', { params }))),
  });
}
