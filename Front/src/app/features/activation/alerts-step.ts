import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { AlertPreferencesForm } from '../alerts/alert-preferences';
import { ActivationShell } from './activation-shell';
import { OnboardingApi } from './onboarding-api';

/** Último paso: por dónde llegan los avisos. */
@Component({
  selector: 'nx-alerts-step',
  imports: [ActivationShell, AlertPreferencesForm, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './activation-form.css',
  template: `
    <nx-activation-shell step="avisos" [owner]="owner()" [company]="context.value()?.companyName ?? ''" [invitedBy]="context.value()?.invitedBy ?? ''" [support]="context.value()?.supportEmail ?? ''">
      <div class="frm">
        <div class="heading">
          <span class="kicker">Paso {{ owner() ? '3 de 3' : '2 de 2' }}</span>
          <h1>¿Cómo quieres enterarte de las cosas?</h1>
          <p class="lead">Dentro de Nexo siempre verás la campana. Elige además por dónde te avisamos lo importante.</p>
        </div>
        <nx-alert-preferences #alerts [onboarding]="true" />
        <div class="actions">
          @if (owner()) { <button class="btn btn-ghost" type="button" [disabled]="alerts.busy()" (click)="back()"><svg [lucideIcon]="icons.back" aria-hidden="true"></svg>Atrás</button> }
          @else { <button class="btn btn-ghost" type="button" [disabled]="alerts.busy()" (click)="enter()">Decidir después</button> }
          <button class="btn btn-primary push" type="button" [disabled]="alerts.busy() || !alerts.ready()" (click)="save(alerts)">
            @if (alerts.busy()) { <svg [lucideIcon]="icons.loader" class="animate-spin" aria-hidden="true"></svg>Guardando… }
            @else { <svg [lucideIcon]="icons.rocket" aria-hidden="true"></svg>Entrar a Nexo }
          </button>
        </div>
      </div>
    </nx-activation-shell>
  `,
})
export class AlertsStep {
  private readonly api = inject(OnboardingApi);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly context = rxResource({ stream: () => this.api.context() });

  protected owner(): boolean {
    return this.context.value()?.isOwner ?? false;
  }

  protected async save(alerts: AlertPreferencesForm): Promise<void> {
    if (await alerts.save()) await this.enter();
  }

  protected back(): Promise<boolean> {
    return this.router.navigateByUrl('/bienvenida/empresa');
  }

  protected enter(): Promise<boolean> {
    return this.router.navigateByUrl('/app');
  }
}
