import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { DateField } from '../../../shared/date';
import { SettingsApi, type AccessInfo } from './settings-data';
import { SettingsStore } from './settings-store';
import { SettingSwitch, SettingTags } from './settings-ui';

@Component({
  selector: 'nx-settings-security',
  imports: [DateField, FormsModule, RouterLink, SettingSwitch, SettingTags],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  styles: `.date{width:170px;flex:none} @media (max-width:640px){.when{flex-wrap:wrap}.when .tx{flex:1 1 100%}}`,
  template: `
    <div class="b">
      @if (!store.view()?.saved) {
        <p class="box a"><span><b>Estas reglas todavía no se aplican.</b> Empiezan a regir la primera vez que guardes este apartado.</span></p>
      }
      <div class="rowc when">
        <div class="tx"><b id="dos">Verificación en dos pasos obligatoria para superadministradores</b>
          <span>Desde esta fecha no podrán usar Nexo hasta activarla en Mi perfil.
            @if (access.hasValue()) { @let a = access.value();
              @if (!a.myTwoFactor) { <a routerLink="/plataforma/perfil">Tú aún no la tienes activa.</a> } @else if (a.adminsWithoutTwoFactor) { Faltan {{ a.adminsWithoutTwoFactor }} de {{ a.admins }}. } @else { Todos la tienen activa. } }</span></div>
        <nx-date-field class="date" rule="agenda" label="Verificación en dos pasos obligatoria desde" required [invalid]="!!store.error('twoFactorFrom')" [ngModel]="store.text('twoFactorFrom')" (ngModelChange)="store.set('twoFactorFrom', $event)" />
      </div>
      @if (store.error('twoFactorFrom'); as e) { <small class="bad" role="alert">{{ e }}</small> }
      <nx-setting-switch label="Exigirla también a los propietarios de empresas" hint="Recomendado: tienen acceso a cobros y datos de sus clientes. Rige desde la misma fecha"
        [on]="store.value('ownersTwoFactor')" (changed)="store.set('ownersTwoFactor', $event)" />
      <div class="rowc"><div class="tx"><b id="reauth">Pedir la contraseña otra vez antes de acciones críticas</b><span>Suspender, cambiar planes, entrar como soporte, exportar</span></div>
        <select #reauth aria-labelledby="reauth" (change)="store.set('reauthMinutes', +reauth.value)">@for (o of reauthOptions; track o[0]) { <option [value]="o[0]" [selected]="o[0] === store.value('reauthMinutes')">{{ o[1] }}</option> }</select></div>
      <div class="rowc"><div class="tx"><b id="idle">Cerrar la sesión por inactividad</b><span>Superadministradores / usuarios de empresa. El modo soporte tiene su propio tiempo</span></div>
        <select #idle aria-labelledby="idle" (change)="store.set('idleMinutes', +idle.value)">@for (o of idleOptions; track o[0]) { <option [value]="o[0]" [selected]="o[0] === store.value('idleMinutes')">{{ o[1] }}</option> }</select></div>
      <div class="rowc"><div class="tx"><b id="tries">Intentos de inicio de sesión antes de bloquear</b><span>La cuenta queda bloqueada 15 minutos y aparece en Auditoría</span></div>
        <select #tries aria-labelledby="tries" (change)="store.set('attempts', +tries.value)">@for (n of [5, 3, 10]; track n) { <option [value]="n" [selected]="n === store.value('attempts')">{{ n }} intentos</option> }</select></div>
      <nx-setting-switch label="Avisar por correo de cada inicio de sesión desde un dispositivo nuevo" hint="Le llega a la persona que entró"
        [on]="store.value('newDeviceEmail')" (changed)="store.set('newDeviceEmail', $event)" />
      <div>
        <nx-setting-tags label="Redes permitidas para superadministradores" optional add="Agregar IP o rango" placeholder="190.152.14.0/24" [items]="networks()" (changed)="store.set('networks', $event)" />
        @if (store.error('networks'); as e) { <small class="bad" role="alert">{{ e }}</small> }
        <p class="note"><small>Vacío: desde cualquier red. No se puede guardar una lista que deje fuera tu IP actual{{ access.hasValue() && access.value().ip ? ' (' + access.value().ip + ')' : '' }}.
          Si tu proveedor cambia tu IP, la quitas en el servidor con <code>nexo.sh quitar-redes</code>.</small></p>
      </div>
    </div>
  `,
})
export class SecuritySection {
  private readonly api = inject(SettingsApi);
  protected readonly store = inject(SettingsStore);
  protected readonly access = rxResource({ stream: () => this.api.info<AccessInfo>('access') });
  protected readonly reauthOptions: [number, string][] = [[15, 'Cada 15 min'], [0, 'Siempre'], [60, 'Cada 1 h']];
  protected readonly idleOptions: [number, string][] = [[30, '30 min / 8 h'], [15, '15 min / 4 h'], [60, '1 h / 12 h']];
  protected readonly networks = computed(() => this.store.value<string[]>('networks') ?? []);
}
