import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { SettingsStore } from './settings-store';
import { SettingSwitch } from './settings-ui';

@Component({
  selector: 'nx-settings-preferences',
  imports: [SettingSwitch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <div class="b">
      <div class="rowc"><div class="tx"><b id="home">Página de inicio</b><span>Lo primero que ves al entrar</span></div>
        <select #home aria-labelledby="home" (change)="store.set('home', home.value)">@for (h of homes; track h[0]) { <option [value]="h[0]" [selected]="h[0] === store.text('home')">{{ h[1] }}</option> }</select></div>
      <nx-setting-switch label="Ocultar espacios de prueba" hint="En Empresas y Auditoría. El Panel nunca los cuenta" [on]="store.value('hideTestSpaces')" (changed)="store.set('hideTestSpaces', $event)" />
      <nx-setting-switch label="Vista compacta" hint="Más filas en listas e historial" [on]="store.value('compact')" (changed)="store.set('compact', $event)" />
      <div class="rowc"><div class="tx"><b id="theme">Tema</b><span>Oscuro: próximamente</span></div>
        <select aria-labelledby="theme"><option>Claro</option><option disabled>Oscuro</option><option disabled>Según el sistema</option></select></div>
    </div>
  `,
})
export class PreferencesSection {
  protected readonly store = inject(SettingsStore);
  protected readonly homes = [['panel', 'Panel'], ['empresas', 'Empresas'], ['soporte', 'Soporte'], ['estado', 'Estado del sistema']];
}
