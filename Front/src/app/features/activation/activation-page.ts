import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { AuthApi } from '../../api/auth';
import { ApiError } from '../../api/core';
import type { ActivationState } from '../../interfaces/auth';
import { Loading } from '../../shared/ui';
import { AccountStep } from './account-step';
import { ActivationLinkState } from './activation-link-state';
import { ActivationShell } from './activation-shell';

/** Destino del botón «Activar mi cuenta» del correo de invitación. */
@Component({
  selector: 'nx-activation-page',
  imports: [AccountStep, ActivationLinkState, ActivationShell, Loading],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './activation-form.css',
  template: `
    @if (link.hasValue()) {
      @let view = link.value();
      @if (view.invitation; as invitation) {
        <nx-activation-shell step="cuenta" [owner]="invitation.isOwner" [company]="invitation.companyName" [invitedBy]="invitation.invitedBy" [support]="view.supportEmail">
          <nx-account-step [invitation]="invitation" [token]="token()" (closed)="link.reload()" />
        </nx-activation-shell>
      } @else {
        <nx-activation-shell>
          <nx-activation-link-state [state]="unusable(view.state)" [token]="token()" [support]="view.supportEmail" />
        </nx-activation-shell>
      }
    } @else if (link.error(); as error) {
      <nx-activation-shell>
        <div class="frm" role="alert">
          <h1>No pudimos abrir el enlace</h1>
          <p class="lead">{{ message(error) }}</p>
          <div class="actions"><button class="btn btn-primary" type="button" (click)="link.reload()">Reintentar</button></div>
        </div>
      </nx-activation-shell>
    } @else {
      <nx-activation-shell><div class="frm"><nx-loading text="Abriendo tu invitación…" /></div></nx-activation-shell>
    }
  `,
})
export class ActivationPage {
  private readonly api = inject(AuthApi);
  readonly token = input.required<string>();

  protected readonly link = rxResource({
    params: () => this.token(),
    stream: ({ params }) => this.api.openActivation(params),
  });

  protected unusable(state: ActivationState): Exclude<ActivationState, 'Valid'> {
    return state === 'Valid' ? 'Invalid' : state;
  }

  protected message(error: Error): string {
    const source = error instanceof ApiError ? error : error.cause;
    if (source instanceof ApiError && source.status === 429) return 'Hubo demasiados intentos desde tu red. Espera un minuto y vuelve a probar.';
    return source instanceof ApiError ? source.message : error.message;
  }
}
