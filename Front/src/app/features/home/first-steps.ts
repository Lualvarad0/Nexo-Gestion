import { ChangeDetectionStrategy, Component, Injectable, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { Api, type ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { Toaster } from '../../shared/toaster';

interface FirstStep { key: string; title: string; detail: string; done: boolean; minutes: number; action: string; link: string }
interface FirstStepsList { companyName: string; startedAt: string; hidden: boolean; done: number; total: number; minutes: number; steps: FirstStep[] }

const DAY = 86_400_000;

/** Lista del propietario o, más corta, la del colaborador. Vale null cuando ya se completó o la persona entró antes de que existiera. */
@Injectable({ providedIn: 'root' })
export class FirstStepsStore {
  private readonly api = inject(Api);
  private readonly auth = inject(AuthStore);
  private readonly list = rxResource({
    params: () => {
      const workspace = this.auth.workspace();
      return this.auth.support() ? undefined : workspace?.id;
    },
    stream: () => this.api.get<FirstStepsList | null>('/onboarding/steps'),
  });
  readonly value = computed(() => (this.list.hasValue() ? this.list.value() : null) ?? null);
  /** Saludo de bienvenida: solo el primer día. */
  readonly welcome = computed(() => {
    const list = this.value();
    return !!list && !list.hidden && Date.now() - Date.parse(list.startedAt) < DAY;
  });

  reload(): void {
    this.list.reload();
  }

  async hide(hidden: boolean): Promise<void> {
    await firstValueFrom(this.api.put<void>('/onboarding/steps', { hidden }));
    this.list.update((list) => list && { ...list, hidden });
  }
}

@Component({
  selector: 'nx-first-steps',
  imports: [LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './first-steps.css',
  template: `
    @if (store.value(); as list) {
      @if (help() || !list.hidden) {
        <section class="card first-steps" aria-labelledby="first-steps-title">
          <header>
            <span class="progress" role="img" [attr.aria-label]="percent() + ' % completado'">
              <svg viewBox="0 0 36 36" aria-hidden="true"><circle cx="18" cy="18" r="15.5" /><circle class="fill" cx="18" cy="18" r="15.5" pathLength="100" [attr.stroke-dasharray]="percent() + ' 100'" /></svg>
              <b aria-hidden="true">{{ percent() }} %</b>
            </span>
            <div class="title"><h2 id="first-steps-title">Primeros pasos</h2><p>{{ list.done }} de {{ list.total }} · te faltan unos {{ list.minutes }} min</p></div>
            <button class="btn btn-sm btn-secondary" type="button" [disabled]="busy()" (click)="toggle(!list.hidden)">
              <svg [lucideIcon]="list.hidden ? icons.eye : icons.eyeOff" aria-hidden="true"></svg>{{ list.hidden ? 'Mostrar en el inicio' : 'Ocultar por ahora' }}
            </button>
          </header>
          <ul>
            @for (step of list.steps; track step.key) {
              <li [class.done]="step.done">
                <span class="tick" aria-hidden="true">@if (step.done) { <svg [lucideIcon]="icons.check"></svg> }</span>
                <span class="ic" [attr.data-step]="step.key" aria-hidden="true"><svg [lucideIcon]="stepIcons[step.key] ?? icons.circle"></svg></span>
                <span class="text"><b>{{ step.title }}</b><span>{{ step.detail }}</span></span>
                @if (step.done) { <span class="time">Hecho</span> }
                @else { <span class="time">{{ step.minutes }} min</span><a class="btn btn-sm btn-secondary" [routerLink]="step.link">{{ step.action }}</a> }
              </li>
            }
          </ul>
        </section>
      }
    }
  `,
})
export class FirstSteps {
  protected readonly store = inject(FirstStepsStore);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly stepIcons: Record<string, (typeof ICONS)[keyof typeof ICONS]> = {
    account: ICONS.user, company: ICONS.building, team: ICONS.users, documents: ICONS.file, whatsapp: ICONS.message, order: ICONS.wrench,
    alerts: ICONS.bell, stock: ICONS.box, visit: ICONS.pin, sale: ICONS.receipt,
  };
  /** En Ayuda y soporte se ve aunque se haya ocultado del inicio. */
  readonly help = input(false);
  protected readonly busy = signal(false);
  protected readonly percent = computed(() => {
    const list = this.store.value();
    return list ? Math.round((list.done / list.total) * 100) : 0;
  });

  constructor() {
    // Las tareas se cumplen en otras pantallas: se vuelve a preguntar al entrar.
    this.store.reload();
  }

  protected async toggle(hidden: boolean): Promise<void> {
    this.busy.set(true);
    try {
      await this.store.hide(hidden);
      this.toaster.show(hidden ? 'Oculta · la encuentras en Ayuda y soporte → Primeros pasos' : 'Primeros pasos vuelve a estar en el inicio.');
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
