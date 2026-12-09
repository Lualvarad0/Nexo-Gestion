import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthStore } from '../../core/auth/auth-store';
import { COMPANY_NAV } from '../../core/navigation';
import { ICONS } from '../../shared/icons';
import { EmptyState, PageHeader } from '../../shared/ui';

@Component({
  selector: 'nx-no-access',
  imports: [EmptyState, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="card">
    <nx-empty [icon]="icons.lock" title="No tienes acceso" text="Tu rol no tiene permiso para ver esta sección. Si lo necesitas, pídelo al administrador de tu empresa.">
      <a class="btn btn-secondary" routerLink="/app/inicio">Ir al inicio</a>
    </nx-empty>
  </div>`,
})
export class NoAccessView {
  protected readonly icons = ICONS;
}

/** Módulo previsto para las siguientes fases. Respeta los permisos igual que los módulos ya construidos. */
@Component({
  selector: 'nx-upcoming-page',
  imports: [EmptyState, PageHeader, NoAccessView],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (navModule(); as m) {
      @if (allowed()) {
        <nx-page-header [title]="m.label" [icon]="m.icon" />
        <div class="card">
          <nx-empty [icon]="icons.clock" title="Este módulo llega en la siguiente fase" text="La estructura, los permisos y el aislamiento por empresa ya están listos para recibirlo." />
        </div>
      } @else {
        <nx-no-access />
      }
    } @else {
      <div class="card"><nx-empty [icon]="icons.search" title="No encontramos esta página" /></div>
    }
  `,
})
export class UpcomingPage {
  private readonly auth = inject(AuthStore);
  protected readonly icons = ICONS;
  readonly module = input<string>('');
  protected readonly navModule = computed(() => COMPANY_NAV.find((m) => m.path === this.module()) ?? null);
  protected readonly allowed = computed(() => this.navModule()?.modules.some((m) => this.auth.can(m)) ?? false);
}

@Component({
  selector: 'nx-not-found-page',
  imports: [EmptyState, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'grid min-h-screen place-items-center p-6' },
  template: `<div class="card w-full max-w-md">
    <nx-empty [icon]="icons.search" title="No encontramos esta página" text="Revisa la dirección o vuelve al inicio.">
      <a class="btn btn-primary" routerLink="/">Ir al inicio</a>
    </nx-empty>
  </div>`,
})
export class NotFoundPage {
  protected readonly icons = ICONS;
}
