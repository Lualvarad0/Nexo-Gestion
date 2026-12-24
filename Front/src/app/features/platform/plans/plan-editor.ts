import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { PlatformApi } from '../../../api/platform';
import type { PlanModule, PlatformPlan, SavePlan } from '../../../interfaces/platform';
import { ICONS } from '../../../shared/icons';
import { Modal } from '../../../shared/modal';
import { Toaster } from '../../../shared/toaster';

export const PLAN_MODULES: [PlanModule, string][] = [
  ['Sales', 'Clientes y ventas'], ['Service', 'Servicio técnico y órdenes'], ['Inventory', 'Inventario y bodegas'], ['Tools', 'Herramientas y kits'], ['Visits', 'Visitas en sitio'],
  ['WhatsApp', 'WhatsApp automático'], ['Reminders', 'Recordatorios y resumen'], ['BranchPermissions', 'Permisos por sucursal'], ['FullExport', 'Exportación completa'],
];

interface Form { name: string; tagline: string; color: string; monthly: string; yearly: string; users: string; branches: string; storage: string; orders: string; support: string; modules: PlanModule[] }

const text = (value: number | null): string => value === null ? '' : String(value).replace('.', ',');
/** Acepta «39», «39,5» y «39.50». NaN si no es un precio. */
const amount = (value: string): number => /^\d{1,5}([.,]\d{1,2})?$/.test(value.trim()) ? Number(value.trim().replace(',', '.')) : NaN;
const whole = (value: string): number | null => value.trim() === '' ? null : /^\d{1,7}$/.test(value.trim()) ? Number(value) : NaN;

/** Crear o editar un plan: precio, límites y módulos. Un límite en blanco es «sin límite». */
@Component({
  selector: 'nx-plan-editor',
  imports: [FormsModule, LucideDynamicIcon, Modal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './plan-form.css',
  template: `
    <nx-modal [title]="plan() ? 'Editar plan ' + plan()!.name : 'Nuevo plan'" (closed)="closed.emit()">
      <div class="r2">
        <label class="f">Nombre<input class="input" maxlength="40" [ngModel]="form().name" (ngModelChange)="set({ name: $event })" /></label>
        <label class="f">Frase corta<input class="input" maxlength="80" [ngModel]="form().tagline" (ngModelChange)="set({ tagline: $event })" /></label>
        <label class="f">Precio mensual (USD, sin IVA)<input class="input" inputmode="decimal" [ngModel]="form().monthly" (ngModelChange)="set({ monthly: $event })" /></label>
        <label class="f">Precio anual<input class="input" inputmode="decimal" aria-describedby="year-hint" [ngModel]="form().yearly" (ngModelChange)="set({ yearly: $event })" /><small id="year-hint">{{ saving() }}</small></label>
        <label class="f">Usuarios<input class="input" inputmode="numeric" placeholder="Sin límite" [ngModel]="form().users" (ngModelChange)="set({ users: $event })" /></label>
        <label class="f">Sucursales<input class="input" inputmode="numeric" placeholder="Sin límite" [ngModel]="form().branches" (ngModelChange)="set({ branches: $event })" /></label>
        <label class="f">Fotos y PDF (GB)<input class="input" inputmode="numeric" placeholder="Sin límite" [ngModel]="form().storage" (ngModelChange)="set({ storage: $event })" /></label>
        <label class="f">Órdenes al mes<input class="input" inputmode="numeric" placeholder="Sin límite" [ngModel]="form().orders" (ngModelChange)="set({ orders: $event })" /></label>
        <label class="f">Respuesta de soporte (horas)<input class="input" inputmode="numeric" [ngModel]="form().support" (ngModelChange)="set({ support: $event })" /></label>
        <label class="f">Color<input class="input" type="color" [ngModel]="form().color" (ngModelChange)="set({ color: $event })" /></label>
      </div>
      <fieldset><legend>Módulos incluidos</legend><div class="md">
        @for (m of modules; track m[0]) { <label><input type="checkbox" [checked]="form().modules.includes(m[0])" (change)="toggle(m[0])" />{{ m[1] }}</label> }
      </div></fieldset>
      @for (w of warnings(); track w) { <p class="box"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg><span>{{ w }}</span></p> }
      @if (error()) { <p class="bad" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg>{{ error() }}</p> }
      <ng-container footer>
        <button type="button" class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="save()"><svg [lucideIcon]="icons.check" aria-hidden="true"></svg>{{ plan() ? 'Guardar' : 'Crear plan' }}</button>
      </ng-container>
    </nx-modal>
  `,
})
export class PlanEditor {
  private readonly api = inject(PlatformApi);
  private readonly toaster = inject(Toaster);
  readonly plan = input.required<PlatformPlan | null>();
  readonly companies = input(0);
  readonly billing = input(false);
  readonly closed = output<void>();
  readonly saved = output<PlatformPlan>();
  protected readonly icons = ICONS;
  protected readonly modules = PLAN_MODULES;
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly form = linkedSignal<Form>(() => {
    const p = this.plan();
    if (!p) return { name: '', tagline: '', color: '#0891b2', monthly: '', yearly: '', users: '', branches: '', storage: '', orders: '', support: '24', modules: ['Sales', 'Service'] };
    return {
      name: p.name, tagline: p.tagline, color: p.color, monthly: text(p.nextMonthlyPrice ?? p.monthlyPrice), yearly: text(p.nextYearlyPrice ?? p.yearlyPrice), users: text(p.maxUsers),
      branches: text(p.maxBranches), storage: text(p.storageGb), orders: text(p.ordersPerMonth), support: String(p.supportHours), modules: p.modules.filter((m) => m.included).map((m) => m.key),
    };
  });
  protected readonly saving = computed(() => {
    const months = 12 - amount(this.form().yearly) / amount(this.form().monthly);
    return Number.isFinite(months) && months >= 0.1 ? `${months.toLocaleString('es-EC', { maximumFractionDigits: 1 })} ${months === 1 ? 'mes' : 'meses'} gratis` : '';
  });
  protected readonly warnings = computed(() => {
    const p = this.plan(), f = this.form(), n = this.companies();
    if (!p) return [];
    const result: string[] = [];
    const who = n === 1 ? 'a la única empresa' : `a las ${n} empresas`;
    const monthly = amount(f.monthly), yearly = amount(f.yearly);
    if ((!isNaN(monthly) && monthly !== (p.nextMonthlyPrice ?? p.monthlyPrice)) || (!isNaN(yearly) && yearly !== (p.nextYearlyPrice ?? p.yearlyPrice)))
      result.push(!n ? 'Ninguna empresa tiene este plan todavía.' : this.billing()
        ? `Cambiar el precio afecta ${who} de este plan desde su próximo cobro, y se les avisa con 30 días.`
        : `Cambiar el precio afecta ${who} de este plan. Con los cobros desactivados rige desde ahora y nadie paga todavía; con cobros activos se les avisa con 30 días.`);
    const lost = p.modules.filter((m) => m.included && !f.modules.includes(m.key)).map((m) => m.label);
    if (n && lost.length) result.push(`${n === 1 ? '1 empresa dejará' : `${n} empresas dejarán`} de ver: ${lost.join(', ')}. Sus datos se conservan.`);
    return result;
  });

  protected set(change: Partial<Form>): void {
    this.form.update((f) => ({ ...f, ...change }));
    this.error.set('');
  }

  protected toggle(key: PlanModule): void {
    const { modules } = this.form();
    this.set({ modules: modules.includes(key) ? modules.filter((m) => m !== key) : [...modules, key] });
  }

  protected async save(): Promise<void> {
    if (this.busy()) return;
    const f = this.form();
    const body: SavePlan = {
      name: f.name.trim(), tagline: f.tagline.trim(), color: f.color, monthlyPrice: amount(f.monthly), yearlyPrice: amount(f.yearly), maxUsers: whole(f.users), maxBranches: whole(f.branches),
      storageGb: whole(f.storage), ordersPerMonth: whole(f.orders), supportHours: whole(f.support) ?? NaN, modules: f.modules,
    };
    if (!body.name) return this.error.set('Escribe el nombre del plan.');
    if (isNaN(body.monthlyPrice) || isNaN(body.yearlyPrice)) return this.error.set('Escribe los dos precios en dólares, por ejemplo 39 o 39,50.');
    if ([body.maxUsers, body.maxBranches, body.storageGb, body.ordersPerMonth].some((v) => v !== null && isNaN(v))) return this.error.set('Los límites son números enteros. Déjalos en blanco si no hay límite.');
    if (isNaN(body.supportHours)) return this.error.set('Escribe en cuántas horas responde soporte.');
    this.busy.set(true);
    try {
      const saved = await firstValueFrom(this.api.savePlan(this.plan()?.key ?? null, body));
      this.toaster.show(this.plan() ? 'Plan guardado.' : 'Plan creado.');
      this.saved.emit(saved);
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
