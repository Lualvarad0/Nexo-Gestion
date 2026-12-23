import { visitLabel } from './visit-label';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { VISIT_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, StatusBadge, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';
import { isoDay } from './visit-dialogs';
import type { Visit } from '../../interfaces/visits';
import { VisitsApi } from '../../api/visits';
import { DateField } from '../../shared/date';

/** Vista para el celular de la persona asignada: su visita actual, el cierre con resultado y la siguiente. */
@Component({
  selector: 'nx-my-visits-page',
  imports: [DateField, Loading, LoadError, EmptyState, StatusBadge, Modal, FormsModule, LucideDynamicIcon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="mx-auto max-w-md">
      <div class="mb-3 flex items-center gap-2">
        <h1 class="m-0 flex-1 text-[22px]">Mis visitas</h1>
        <span class="small muted">Hoy {{ todayLabel }} · {{ openCount() }} por realizar</span>
      </div>
      @if (visits.isLoading() && !visits.hasValue()) {
        <nx-loading />
      } @else if (visits.error()) {
        <nx-load-error message="No pudimos cargar tus visitas." />
      } @else if (current(); as v) {
        <section class="card mb-3 p-4">
          <div class="flex items-center gap-2">
            <span class="mono small muted flex-1">{{ v.code }} · {{ v.date | date: 'dd/MM/yyyy' : 'UTC' }} {{ v.time.slice(0, 5) }}</span>
            <nx-status [look]="statuses[v.status]" />
          </div>
          <h2 class="mt-1 mb-1 text-[19px]">{{ v.customer }}</h2>
          <p class="mt-0 mb-2.5">@if (v.visitType) { <b class="block">{{ visitLabel(v.visitType) }}</b> }{{ v.reason }}</p>
          <a class="small flex items-center gap-1.5" [href]="mapUrl(v)" target="_blank" rel="noopener"><svg [lucideIcon]="icons.pin" class="size-4" aria-hidden="true"></svg>{{ v.address }}, {{ v.city }}</a>
          @if (v.customerPhone) {
            <a class="small mt-1 flex items-center gap-1.5" [href]="'tel:' + v.customerPhone.replaceAll(' ', '')"><svg [lucideIcon]="icons.phone" class="size-4" aria-hidden="true"></svg>{{ v.customerPhone }}{{ v.contactName ? ' · ' + v.contactName : '' }}</a>
          }
        </section>

        @if (error(); as e) {
          <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
        }
        @if (v.status === 'Done') {
          <div class="alert alert-ok mb-3"><svg [lucideIcon]="icons.ok" aria-hidden="true"></svg><div><b>Visita realizada.</b> {{ v.result }}</div></div>
          <button class="btn btn-primary h-12 w-full text-base" (click)="followUp.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Crear seguimiento</button>
        } @else {
          @if (v.status !== 'Started') {
            <button class="btn btn-secondary mb-3 h-12 w-full text-base" [disabled]="busy()" (click)="run(api.start(v.id), 'Visita iniciada.')"><svg [lucideIcon]="icons.play" aria-hidden="true"></svg>Iniciar visita</button>
          }
          <div class="field mb-2.5"><label for="mr">Resultado <span class="req">*</span></label><textarea id="mr" class="input text-base" rows="3" placeholder="¿Qué se hizo?" [(ngModel)]="result"></textarea></div>
          <div class="field mb-2.5"><label for="mn">Notas</label><textarea id="mn" class="input text-base" rows="2" placeholder="Observaciones para la oficina" [(ngModel)]="note"></textarea></div>
          <div class="field mb-2.5"><label for="mx">Próxima acción</label><input id="mx" class="input text-base" placeholder="Ej.: Enviar cotización" [(ngModel)]="nextAction" /></div>
          <label class="btn btn-secondary mb-2.5 h-12 w-full cursor-pointer text-base">
            <svg [lucideIcon]="icons.camera" aria-hidden="true"></svg>Tomar o adjuntar foto{{ v.attachments.length ? ' (' + v.attachments.length + ')' : '' }}
            <input type="file" accept="image/*" capture="environment" class="sr-only" (change)="attach(v, $any($event.target))" />
          </label>
          <button class="btn btn-primary h-12 w-full text-base" [disabled]="busy()" (click)="complete(v)"><svg [lucideIcon]="icons.ok" aria-hidden="true"></svg>Marcar como realizada</button>
        }

        @if (v.notes.length) {
          <section class="card mt-3 p-3">
            <b class="small">Notas</b>
            @for (n of v.notes; track $index) {
              <p class="small mt-1.5 mb-0">{{ n.text }} <span class="muted">· {{ n.at | date: 'dd/MM HH:mm' }}</span></p>
            }
          </section>
        }

        <hr class="my-4 border-line" />
        <b class="small muted">SIGUIENTE VISITA</b>
        @if (next(); as n) {
          <button class="card mt-2 flex w-full items-center gap-2.5 p-3 text-left" (click)="select(n.id)">
            <span class="flex-1"><b class="block">{{ n.time.slice(0, 5) }} · {{ n.customer }}</b><span class="small muted">{{ n.date | date: 'dd/MM/yyyy' : 'UTC' }} · {{ n.city }} · {{ n.reason }}</span></span>
            <svg [lucideIcon]="icons.back" class="size-4 rotate-180" aria-hidden="true"></svg>
          </button>
        } @else {
          <p class="small muted">No hay más visitas asignadas.</p>
        }
      } @else {
        <div class="card"><nx-empty [icon]="icons.ok" title="No tienes visitas pendientes" text="Cuando te asignen una visita aparecerá aquí." /></div>
      }
    </div>

    @if (followUp() && current(); as v) {
      <nx-modal title="Crear seguimiento" [subtitle]="v.customer" (closed)="followUp.set(false)">
        <div class="field"><label for="fu1">Qué hay que hacer <span class="req">*</span></label><input id="fu1" class="input" [(ngModel)]="followUpText" /></div>
        <div class="field mt-2"><label for="fu2">Para el</label><nx-date-field inputId="fu2" rule="visita" required [(ngModel)]="followUpDue" /></div>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="followUp.set(false)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="busy() || !followUpText.trim()"
            (click)="run(api.followUp(v.id, { description: followUpText.trim(), dueOn: followUpDue }), 'Seguimiento creado.'); followUp.set(false)">Crear seguimiento</button>
        </ng-container>
      </nx-modal>
    }
  `,
})
export class MyVisitsPage {
  protected readonly visitLabel = visitLabel;
  protected readonly auth = inject(AuthStore);
  protected readonly api = inject(VisitsApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly statuses = VISIT_STATUS;
  protected readonly today = isoDay(new Date());
  protected readonly todayLabel = this.today.split('-').reverse().join('/');
  protected readonly visits = rxResource({ stream: () => this.api.mine() });
  protected readonly selected = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly followUp = signal(false);
  protected result = '';
  protected note = '';
  protected nextAction = '';
  protected followUpText = '';
  protected followUpDue = isoDay(new Date(Date.now() + 3 * 86_400_000));

  private readonly open = computed(() => (this.visits.value() ?? []).filter((v) => v.status !== 'Done' && v.status !== 'Cancelled'));
  protected readonly openCount = computed(() => this.open().length);
  protected readonly current = computed(() => {
    const all = this.visits.value() ?? [];
    return all.find((v) => v.id === this.selected()) ?? this.open()[0] ?? all.find((v) => v.status === 'Done') ?? null;
  });
  protected readonly next = computed(() => this.open().find((v) => v.id !== this.current()?.id) ?? null);

  constructor() {
    effect(() => {
      const v = this.current();
      untracked(() => {
        this.result = v?.result ?? '';
        this.nextAction = v?.nextAction ?? '';
        this.note = '';
        this.followUpText = v?.nextAction ?? '';
      });
    });
  }

  protected mapUrl(v: Visit): string {
    return `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(`${v.address}, ${v.city}, Ecuador`)}`;
  }

  protected select(id: string): void {
    this.error.set(null);
    this.selected.set(id);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  protected async complete(v: Visit): Promise<void> {
    if (!this.result.trim()) {
      this.error.set('Escribe el resultado antes de marcarla.');
      return;
    }
    this.selected.set(v.id);
    await this.run(this.api.complete(v.id, { result: this.result.trim(), nextAction: this.nextAction.trim() || null, note: this.note.trim() || null }),
      'Visita marcada como realizada.');
  }

  protected async attach(v: Visit, input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    if (!file) return;
    this.selected.set(v.id);
    await this.run(this.api.attach(v.id, file.name), 'Foto adjuntada.');
    input.value = '';
  }

  protected async run(call: Observable<void>, message: string): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(call, { defaultValue: undefined });
      this.toaster.show(message);
      this.visits.reload();
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
