import { ChangeDetectionStrategy, Component, computed, ElementRef, inject, input, linkedSignal, output, signal, viewChild } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon, LucideGift } from '@lucide/angular';
import { catchError, firstValueFrom, map, of } from 'rxjs';
import { PlatformApi } from '../../../api/platform';
import type { CompanyItem, PlanEnd, PlanPayment } from '../../../interfaces/platform';
import { DateField, addDays, addMonths, todayInEcuador as today } from '../../../shared/date';
import { ICONS } from '../../../shared/icons';
import { Modal } from '../../../shared/modal';
import { Toaster } from '../../../shared/toaster';
import { LoadError, Loading } from '../../../shared/ui';
import { planSummary, shortDate, termsText } from './plan-text';

export const TRIAL_DAYS = 14;

/** Asignar o cambiar el plan de una empresa, con la comparación «Ahora → Nuevo». */
@Component({
  selector: 'nx-plan-dialog',
  imports: [DateField, FormsModule, LoadError, Loading, LucideDynamicIcon, Modal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './plan-dialog.css',
  template: `
    <nx-modal [title]="(company().plan ? 'Cambiar plan de ' : 'Asignar plan a ') + company().name" (closed)="closed.emit()">
      @if (plans.error()) {
        <nx-load-error message="No pudimos cargar los planes."><button type="button" class="btn btn-secondary" (click)="plans.reload()">Reintentar</button></nx-load-error>
      } @else if (!next()) { <nx-loading /> } @else {
        <div class="cmp">
          <div><span>Ahora</span><b>{{ company().planName ?? 'Sin plan' }}</b><span>{{ nowText() }}</span></div>
          <svg [lucideIcon]="icons.next" aria-label="pasa a"></svg>
          <div aria-live="polite"><span>Nuevo</span><b>{{ next()!.name }}</b><span>{{ nextText() }}</span></div>
        </div>
        <label class="f">Nuevo plan
          <select class="input" [ngModel]="planKey()" (ngModelChange)="planKey.set($event)">
            @for (p of plans.value(); track p.key) { <option [value]="p.key">{{ p.name }} · {{ '$' + p.monthlyPrice }}</option> }
          </select>
        </label>
        <div class="f" role="group" aria-label="Forma de pago">Forma de pago
          <div class="pay">
            @for (o of payments(); track o.key) {
              <button type="button" [class.on]="payment() === o.key" [attr.aria-pressed]="payment() === o.key" [disabled]="o.off" [title]="o.off ? 'Activa los cobros primero' : ''" (click)="payment.set(o.key)">
                <svg [lucideIcon]="o.icon" aria-hidden="true"></svg><b>{{ o.label }}</b><span>{{ o.hint }}</span>
              </button>
            }
          </div>
        </div>
        @if (payment() !== 'Paid') {
          <div class="r2">
            @if (payment() === 'Courtesy') {
              <label class="f">Sin costo hasta
                <select class="input" [ngModel]="length()" (ngModelChange)="length.set($event)">
                  @for (o of lengths; track o.key) { <option [value]="o.key">{{ o.label }}</option> }
                </select>
              </label>
            }
            @if (payment() === 'Trial' || length() !== 'none') {
              <label class="f">Al terminar
                <select class="input" [ngModel]="atEnd()" (ngModelChange)="atEnd.set($event)">
                  <option value="NotifyMe">Avisarme {{ payment() === 'Trial' ? 3 : 7 }} días antes</option>
                  <option value="MoveToBasic">Pasar a {{ basicName() }}</option>
                  <option value="MoveToPaid">Pasar a pagado cuando haya cobros</option>
                </select>
              </label>
            }
            @if (payment() === 'Courtesy' && length() === 'date') {
              <label class="f" for="plan-until">Último día sin costo
                <nx-date-field inputId="plan-until" rule="plazo" required [ngModel]="date()" (ngModelChange)="date.set($event)" />
              </label>
            }
          </div>
        }
        <label class="f">Motivo (obligatorio, queda en Auditoría)
          <input #reasonBox class="input" maxlength="300" placeholder="Ej.: empresa piloto, primeros 3 meses gratis" [ngModel]="reason()" (ngModelChange)="reason.set($event); error.set('')"
            [attr.aria-invalid]="!!error() || null" [attr.aria-describedby]="error() ? 'plan-error' : null" />
        </label>
        @if (error(); as e) { <p id="plan-error" class="bad" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg>{{ e }}</p> }
        @for (w of warnings(); track w) { <p class="box a"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg><span>{{ w }}</span></p> }
        <p class="box i"><svg [lucideIcon]="payment() === 'Trial' ? icons.waiting : gift" aria-hidden="true"></svg><span>{{ note() }}</span></p>
      }
      <ng-container footer>
        <button type="button" class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button type="button" class="btn btn-primary" [disabled]="busy() || !next()" (click)="save()"><svg [lucideIcon]="icons.check" aria-hidden="true"></svg>{{ company().plan ? 'Cambiar plan' : 'Asignar plan' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class PlanDialog {
  private readonly api = inject(PlatformApi);
  private readonly toaster = inject(Toaster);
  private readonly reasonBox = viewChild<ElementRef<HTMLInputElement>>('reasonBox');
  readonly company = input.required<CompanyItem>();

  /** Plan con el que se abre. Sin él, el que ya tiene la empresa o el segundo de la lista. */
  readonly plan = input<string | null>(null);
  readonly closed = output<void>();
  readonly saved = output<CompanyItem>();

  protected readonly icons = ICONS;
  protected readonly gift = LucideGift.icon;
  protected readonly plans = rxResource({ stream: () => this.api.plans() });
  /** Con los cobros activos se puede elegir «Pagado». */
  private readonly billing = toSignal(this.api.billing().pipe(map((b) => b.active), catchError(() => of(false))), { initialValue: false });
  protected readonly planKey = linkedSignal<string>(() => {
    const all = this.plans.value() ?? [];
    return this.plan() ?? this.company().plan ?? (all[1] ?? all[0])?.key ?? '';
  });
  protected readonly payment = signal<PlanPayment>('Courtesy');
  protected readonly length = signal<'3' | '6' | 'date' | 'none'>('3');
  protected readonly date = signal(addMonths(today(), 3));
  protected readonly atEnd = signal<PlanEnd>('NotifyMe');
  protected readonly reason = signal('');
  protected readonly error = signal('');
  protected readonly busy = signal(false);
  protected readonly lengths = [
    { key: '3', label: `3 meses (${shortDate(addMonths(today(), 3))})` }, { key: '6', label: `6 meses (${shortDate(addMonths(today(), 6))})` },
    { key: 'date', label: 'Elegir una fecha' }, { key: 'none', label: 'Sin fecha (hasta que yo lo cambie)' },
  ];
  protected readonly payments = computed(() => [
    { key: 'Courtesy' as const, label: 'Cortesía', hint: 'Sin costo', icon: this.gift, off: false },
    { key: 'Trial' as const, label: 'Prueba', hint: `${TRIAL_DAYS} días gratis`, icon: ICONS.waiting, off: false },
    { key: 'Paid' as const, label: 'Pagado', hint: this.billing() ? 'Entra en los cobros' : 'Cobros desactivados', icon: ICONS.dollar, off: !this.billing() },
  ]);
  protected readonly next = computed(() => this.plans.value()?.find((p) => p.key === this.planKey()) ?? null);
  protected readonly basicName = computed(() => this.plans.value()?.find((p) => p.key === 'Basic')?.name ?? 'Básico');
  private readonly current = computed(() => this.plans.value()?.find((p) => p.key === this.company().plan) ?? null);
  /** El cupo propio de la empresa se conserva mientras siga en el mismo plan. */
  private readonly nextLimit = computed(() => this.planKey() === this.company().plan ? this.company().userLimit : this.next()?.maxUsers ?? null);
  protected readonly nowText = computed(() => {
    const plan = this.current();
    if (!plan) return 'no puede activarse';
    const terms = this.company().subscription;
    return planSummary(plan, this.company().userLimit) + (terms && terms.payment !== 'Paid' ? ` · ${termsText(terms)}` : '');
  });
  protected readonly nextText = computed(() => { const plan = this.next(); return plan ? planSummary(plan, this.nextLimit()) : ''; });
  protected readonly until = computed(() => {
    if (this.payment() === 'Trial') return addDays(today(), TRIAL_DAYS);
    if (this.payment() === 'Paid' || this.length() === 'none') return null;
    return this.length() === 'date' ? this.date() : addMonths(today(), Number(this.length()));
  });
  protected readonly note = computed(() => {
    const name = this.next()?.name ?? '';
    if (this.payment() === 'Paid') return `Entra en los cobros del plan ${name}. El propietario ve «Plan ${name}» en su Configuración.`;
    if (this.payment() === 'Trial') return `Prueba de ${TRIAL_DAYS} días con todo el plan. Te avisamos 3 días antes de que termine.` +
      (this.company().status === 'Pending' ? ' Empieza a contar cuando la empresa se active.' : '');
    return `La empresa tendrá todo lo del plan sin pagar. El propietario ve «Plan ${name} · ${termsText({ payment: 'Courtesy', until: this.until() })}» en su Configuración, sin datos de pago.`;
  });
  protected readonly warnings = computed(() => {
    const company = this.company(), next = this.next(), current = this.current(), limit = this.nextLimit();
    const result: string[] = [];
    const used = company.users + company.pendingInvitations;
    if (limit !== null && used > limit) result.push(`Usa ${used} cupos y este plan incluye ${limit}. Nadie pierde acceso, pero no podrá sumar a más personas.`);
    const lost = (current?.modules ?? []).filter((m) => m.included && !next?.modules.find((n) => n.key === m.key)?.included).map((m) => m.label);
    if (lost.length) result.push(`Dejará de ver: ${lost.join(', ')}. Sus datos se conservan.`);
    return result;
  });

  protected async save(): Promise<void> {
    if (this.busy()) return;
    if (!this.reason().trim()) return this.fail('Escribe el motivo: queda en Auditoría.');
    if (this.payment() === 'Courtesy' && this.length() === 'date' && !this.date()) { this.error.set('Escribe el último día sin costo.'); return; }
    this.busy.set(true);
    try {
      const saved = await firstValueFrom(this.api.assignPlan(this.company().id, {
        plan: this.planKey(), payment: this.payment(), until: this.payment() === 'Courtesy' ? this.until() : null,
        atEnd: this.payment() === 'Paid' || !this.until() ? null : this.atEnd(), reason: this.reason().trim(),
      }));
      this.toaster.show('Plan asignado. Se avisó al propietario y quedó en Auditoría.');
      this.saved.emit(saved);
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }

  private fail(message: string): void {
    this.error.set(message);
    this.reasonBox()?.nativeElement.focus();
  }
}
