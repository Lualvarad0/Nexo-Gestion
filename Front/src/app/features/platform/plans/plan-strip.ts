import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { LucideCreditCard, LucideDynamicIcon, LucideGauge, LucideGift } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { PlatformApi } from '../../../api/platform';
import type { BillingState } from '../../../interfaces/platform';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { ICONS } from '../../../shared/icons';
import { Toaster } from '../../../shared/toaster';
import { price } from './plan-text';

/** Franja de «Planes y límites»: cobros con su interruptor, lo cobrado, las cortesías y quién está al límite. */
@Component({
  selector: 'nx-plan-strip',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './plan-strip.css',
  template: `
    <div class="cob"><i class="v"><svg [lucideIcon]="card" aria-hidden="true"></svg></i>
      <div><span id="billing-label">Cobros</span><b>{{ billing().active ? 'Activos · puedes elegir «Pagado»' : 'Desactivados · puedes dar planes sin costo' }}</b></div>
      <button type="button" class="sw" role="switch" aria-labelledby="billing-label" [attr.aria-checked]="billing().active" [disabled]="busy()" (click)="toggle()"><i></i></button>
    </div>
    <div><i class="g"><svg [lucideIcon]="icons.dollar" aria-hidden="true"></svg></i>
      <div><span>Cobrado este mes</span><b>{{ money(billing().collected) }}</b><small>{{ expected() }}</small></div></div>
    <div><i class="v"><svg [lucideIcon]="gift" aria-hidden="true"></svg></i>
      <div><span>En cortesía</span><b>{{ courtesy().length }}</b><small>{{ names() }}</small></div></div>
    <div><i class="a"><svg [lucideIcon]="gauge" aria-hidden="true"></svg></i>
      <div><span>Al límite o en gracia</span><b>{{ atLimit() }}</b></div></div>
  `,
})
export class PlanStrip {
  private readonly api = inject(PlatformApi);
  private readonly confirm = inject(ConfirmDialogService);
  private readonly toaster = inject(Toaster);
  readonly billing = input.required<BillingState>();
  readonly courtesy = input<string[]>([]);
  readonly atLimit = input(0);
  readonly changed = output<void>();
  protected readonly icons = ICONS;
  protected readonly card = LucideCreditCard.icon;
  protected readonly gift = LucideGift.icon;
  protected readonly gauge = LucideGauge.icon;
  protected readonly money = price;
  protected readonly busy = signal(false);
  protected readonly expected = computed(() => {
    const { active, expected } = this.billing();
    return active ? `${price(expected)} al mes por cobrar` : `${price(expected)} al activar cobros`;
  });
  protected readonly names = computed(() => { const [first, ...rest] = this.courtesy(); return first ? first + (rest.length ? ` y ${rest.length} más` : '') : ''; });

  protected async toggle(): Promise<void> {
    const { active, payingCompanies: n } = this.billing();
    const companies = n === 1 ? '1 empresa tiene' : `${n} empresas tienen`;
    const choice = await this.confirm.confirm(active ? {
      title: '¿Desactivar los cobros?', message: `No se generará ningún cobro y «Pagado» no se podrá elegir. ${companies} hoy el plan pagado y lo conservan.`,
      tone: 'warning', confirmText: 'Desactivar cobros',
    } : {
      title: '¿Activar los cobros?', message: `Podrás elegir «Pagado» al asignar un plan. ${companies} hoy el plan pagado. Nexo todavía no cobra por su cuenta: esto no descuenta dinero a nadie.`,
      tone: 'warning', confirmText: 'Activar cobros',
    });
    if (choice !== 'confirm') return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.setBilling(!active));
      this.toaster.show(active ? 'Cobros desactivados.' : 'Cobros activos.');
      this.changed.emit();
    } catch (e) {
      this.toaster.show((e as Error).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
