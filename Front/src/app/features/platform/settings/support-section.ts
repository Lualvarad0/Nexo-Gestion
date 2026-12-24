import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { SettingsStore } from './settings-store';
import { SettingSwitch, SettingTags } from './settings-ui';

@Component({
  selector: 'nx-settings-support',
  imports: [SettingSwitch, SettingTags],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <div class="b">
      <div class="two">
        <label class="f">Duración por defecto
          <select #time (change)="store.set('defaultMinutes', +time.value)">@for (o of durations; track o[0]) { <option [value]="o[0]" [selected]="o[0] === store.value('defaultMinutes')">{{ o[1] }}</option> }</select></label>
        <label class="f">Máximo con ampliaciones
          <select #max (change)="store.set('maximumHours', +max.value)">@for (h of [2, 4, 8]; track h) { <option [value]="h" [selected]="h === store.value('maximumHours')">{{ h }} h</option> }</select></label>
      </div>
      <nx-setting-switch label="Siempre en solo lectura" hint="Soporte puede ver, pero no cambiar datos de una empresa. No se puede desactivar" [on]="true" fixed />
      <nx-setting-switch label="Avisar al propietario al entrar" hint="Le llega un correo con el motivo y la duración" [on]="store.value('notifyOwner')" (changed)="store.set('notifyOwner', $event)" />
      <div>
        <nx-setting-tags label="Motivos frecuentes" placeholder="Escribe un motivo y Enter" [items]="reasons()" (changed)="store.set('reasons', $event)" />
        @if (store.error('reasons'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else { <small>Aparecen como sugerencias al entrar a una empresa.</small> }
      </div>
    </div>
  `,
})
export class SupportSection {
  protected readonly store = inject(SettingsStore);
  protected readonly durations: [number, string][] = [[30, '30 min'], [60, '1 h'], [120, '2 h']];
  protected readonly reasons = computed(() => this.store.value<string[]>('reasons') ?? []);
}
