import { formatCurrency, formatNumber } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { DateField } from '../../../shared/date';
import { SettingsApi, type ServerInfo } from './settings-data';
import { SettingsStore } from './settings-store';
import { SettingCommands, SettingFacts, type Fact } from './settings-ui';

const LOCALE = 'es-EC';

@Component({
  selector: 'nx-settings-server',
  imports: [DateField, FormsModule, SettingCommands, SettingFacts],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <div class="b">
      <p class="box a"><span><b>El plan gratuito de AWS vence a los 6 meses o al acabarse el crédito.</b> Ese día AWS suspende la cuenta y Nexo deja de funcionar. Pasa a plan de pago o muda el servidor antes.</span></p>
      <div class="two">
        <label class="f">Crédito restante en USD (cópialo de la consola de AWS)
          <input #credit inputmode="decimal" maxlength="10" placeholder="96,40" [value]="typed()" (input)="type(credit.value)" [attr.aria-invalid]="!!store.error('credit') || null" />
          @if (store.error('credit'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else { <small>Te avisamos al bajar de $40.</small> }</label>
        <div class="f"><label for="aws-fin">Fin del plan gratuito</label>
          <nx-date-field rule="agenda" inputId="aws-fin" [invalid]="!!store.error('freePlanEnds')" [ngModel]="store.value('freePlanEnds')" (ngModelChange)="store.set('freePlanEnds', $event || null)" />
          @if (store.error('freePlanEnds'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else { <small>Te avisamos 30 días antes.</small> }</div>
      </div>
      <nx-setting-facts [facts]="facts()" />
      <nx-setting-commands title="En la consola de AWS" [commands]="paths"><small>Nexo no cambia nada en AWS: copia la ruta y hazlo en su consola.</small></nx-setting-commands>
    </div>
  `,
})
export class ServerSection {
  private readonly api = inject(SettingsApi);
  protected readonly store = inject(SettingsStore);
  private readonly info = rxResource({ params: () => this.store.saves(), stream: () => this.api.info<ServerInfo>('server') });
  protected readonly facts = computed<Fact[]>(() => {
    const s = this.info.hasValue() ? this.info.value() : null;
    const n = (value: number) => formatNumber(value, LOCALE, '1.0-1');
    return [
      { label: 'Proveedor', value: s?.provider && [s.provider, s.region].filter(Boolean).join(' · ') },
      { label: 'Servidor', value: s?.instance && [s.instance, s.memory].filter(Boolean).join(' · ') },
      { label: 'Costo estimado', value: s?.monthlyCost ? formatCurrency(s.monthlyCost, LOCALE, '$', 'USD') + ' / mes' : null },
      { label: 'Duración del crédito', value: s?.creditMonths != null ? `≈ ${n(s.creditMonths)} meses` : s?.monthlyCost ? 'Escribe el crédito restante' : null },
      { label: 'Disco libre', value: s && `${n(s.diskFreeGb)} GB de ${n(s.diskTotalGb)} GB`, tone: s && s.diskFreeGb / s.diskTotalGb < 0.15 ? 'warn' : undefined },
      { label: 'Estado', value: s && 'En línea' },
    ];
  });
  protected readonly paths = [
    ['Cambiar el tamaño del servidor', 'EC2 › Actions › Instance settings › Change instance type'], ['Presupuesto y alertas de costo', 'Billing › Budgets › Create budget'],
    ['Abrir SSH a tu IP nueva', 'EC2 › Security groups › SSH › My IP'],
  ] as const;

  /** Lo escrito se conserva tal cual; solo se vuelve a formatear cuando cambia lo guardado. */
  protected readonly typed = linkedSignal<{ saved: unknown; clean: boolean }, string>({
    source: () => ({ saved: this.store.view()?.data['credit'], clean: this.store.changes() === 0 }),
    computation: ({ saved, clean }, previous) => (previous && !clean ? previous.value : saved == null ? '' : formatNumber(Number(saved), LOCALE, '1.2-2')),
  });

  protected type(text: string): void {
    this.typed.set(text);
    // 1.250,50 y 1250.50 valen lo mismo.
    const clean = text.replace(/[\s$]/g, '');
    const value = Number(clean.includes(',') ? clean.replace(/\./g, '').replace(',', '.') : clean);
    this.store.set('credit', clean === '' ? null : Number.isFinite(value) ? value : -1);
  }
}
