import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { PlatformBrand } from '../../core/platform-brand';
import { ICONS } from '../../shared/icons';

export type ActivationStep = 'cuenta' | 'empresa' | 'avisos';

/** Pasos que ve cada persona: solo el propietario revisa los datos de la empresa. */
export function activationSteps(owner: boolean): ActivationStep[] {
  return owner ? ['cuenta', 'empresa', 'avisos'] : ['cuenta', 'avisos'];
}

const STEPS: Record<ActivationStep, { title: string; text: string }> = {
  cuenta: { title: 'Tu cuenta', text: 'Nombre y contraseña' },
  empresa: { title: 'Tu empresa', text: 'RUC, logo y dirección' },
  avisos: { title: 'Avisos', text: 'Cómo te enteras de todo' },
};

/** Marco común de la activación: bienvenida y pasos a la izquierda (arriba en el teléfono), formulario a la derecha. */
@Component({
  selector: 'nx-activation-shell',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './activation-shell.css',
  template: `
    <div class="act" [style]="brand.style()">
      <aside class="brand">
        <div class="mark">@if (brand.value().logo; as logo) { <img [src]="logo" width="28" height="28" alt="" /> } @else { <span aria-hidden="true">N</span> }{{ brand.value().name }}</div>
        @if (step(); as current) {
          <h2>Bienvenido a {{ company() }}</h2>
          <p>{{ count() }} pasos y empiezas a {{ owner() ? 'registrar órdenes, clientes y ventas' : 'trabajar con tu equipo' }}.</p>
          <ol class="steps" aria-label="Pasos para activar tu cuenta">
            @for (item of steps(); track item.key; let i = $index) {
              <li [class.on]="item.key === current" [class.ok]="i < position()" [attr.aria-current]="item.key === current ? 'step' : null">
                <span class="n">
                  @if (i < position()) { <svg [lucideIcon]="icons.check" aria-hidden="true"></svg><span class="sr-only">Listo</span> } @else { {{ i + 1 }} }
                </span>
                <span><b>{{ item.title }}</b><span class="hint">{{ item.text }}</span></span>
              </li>
            }
          </ol>
          <div class="who">
            <span class="av" aria-hidden="true">{{ initials() }}</span>
            <span>Te invitó <b>{{ invitedBy() }}</b><br /><span class="help">¿Necesitas ayuda? <a [href]="'mailto:' + support()">{{ support() }}</a></span></span>
          </div>
        } @else {
          <h2>Activa tu cuenta</h2>
          <p>Clientes, ventas, servicio técnico e inventario en un solo lugar.</p>
        }
      </aside>
      <main><ng-content /></main>
    </div>
  `,
})
export class ActivationShell {
  protected readonly icons = ICONS;
  protected readonly brand = inject(PlatformBrand);
  readonly step = input<ActivationStep | null>(null);
  readonly owner = input(false);
  readonly company = input('');
  readonly invitedBy = input('');
  readonly support = input('');

  protected readonly steps = computed(() => activationSteps(this.owner()).map((key) => ({ key, ...STEPS[key] })));
  protected readonly count = computed(() => (this.steps().length === 3 ? 'Tres' : 'Dos'));
  protected readonly position = computed(() => this.steps().findIndex((item) => item.key === this.step()));
  protected readonly initials = computed(() =>
    this.invitedBy().split(/\s+/).filter(Boolean).slice(0, 2).map((part) => part[0]).join('').toUpperCase());
}
