import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import {
  LucideBuilding2, LucideChartColumn, LucideCircleX, LucideDatabase, LucideDynamicIcon, LucideGauge, LucideKeyRound, LucideLifeBuoy, LucideLock, LucideMailX, LucideShieldX, type LucideIconData,
} from '@lucide/angular';
import { PushDevice } from '../../../core/push-device';
import { SettingsStore } from './settings-store';
import { SettingSwitch } from './settings-ui';

type Channel = 'app' | 'push' | 'email';
type Channels = Record<Channel, boolean>;

@Component({
  selector: 'nx-settings-alerts',
  imports: [LucideDynamicIcon, SettingSwitch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  styles: `
    table{width:100%;border-collapse:collapse;font-size:13px}th{font-size:11px;font-weight:400;color:var(--mut);background:#fafbfd;padding:8px 6px;text-align:center}th:first-child,td:first-child{text-align:left;padding-left:16px}
    td{padding:10px 6px;border-top:1px solid #f0f2f6;text-align:center;width:72px}td:first-child{width:auto;font-weight:500}td b{display:flex;gap:8px;align-items:center;font-weight:500}td b svg{font-size:17px}
    input{width:20px;height:20px;accent-color:var(--acc);margin:0;vertical-align:middle}.lk{margin:auto;color:var(--mut);font-size:16px}.red{color:var(--r3)}.teal{color:var(--t3)}.blue{color:var(--b3)}.amber{color:var(--a3)}.violet{color:var(--v3)}
    .b{border-top:1px solid #f0f2f6} @media (max-width:640px){td{width:48px}}
  `,
  template: `
    <table>
      <thead><tr><th scope="col">Aviso</th><th scope="col">Nexo</th><th scope="col">Push</th><th scope="col">Correo</th></tr></thead>
      <tbody>
        @for (t of topics; track t.key) {
          <tr><td><b><svg [lucideIcon]="t.icon" [class]="t.tone" aria-hidden="true"></svg>{{ t.name }}</b></td>
            @for (c of channels; track c.key) {
              <td>@if (t.locked.includes(c.key)) { <svg class="lk" [lucideIcon]="lock" role="img" [attr.aria-label]="t.name + ' por ' + c.name + ': siempre llega'"></svg> }
                @else { <input type="checkbox" [checked]="of(t.key)[c.key]" [attr.aria-label]="t.name + ' por ' + c.name" (change)="toggle(t.key, c.key)" /> }</td>
            }</tr>
        }
      </tbody>
    </table>
    <div class="b">
      <nx-setting-switch label="Horario silencioso de 22:00 a 07:00" hint="Sin push en ese horario, salvo caídas" [on]="store.value('quiet')" (changed)="store.set('quiet', $event)" />
      <nx-setting-switch label="Recibir push en este navegador" [hint]="push.message() || 'Se activa en cada equipo por separado y no necesita guardar'" [on]="push.subscribed()" (changed)="push.toggle()" />
    </div>
  `,
})
export class AlertsSection {
  protected readonly store = inject(SettingsStore);
  protected readonly push = inject(PushDevice);
  protected readonly lock = LucideLock.icon;
  protected readonly channels: { key: Channel; name: string }[] = [{ key: 'app', name: 'Nexo' }, { key: 'push', name: 'push' }, { key: 'email', name: 'correo' }];
  protected readonly topics: { key: string; name: string; icon: LucideIconData; tone: string; locked: Channel[] }[] = [
    { key: 'service', name: 'Un servicio se cae', icon: LucideCircleX.icon, tone: 'red', locked: ['app', 'email'] },
    { key: 'audit', name: 'Falla la verificación de Auditoría', icon: LucideShieldX.icon, tone: 'red', locked: ['app', 'push', 'email'] },
    { key: 'backup', name: 'Falla la copia de seguridad', icon: LucideDatabase.icon, tone: 'red', locked: ['app', 'email'] },
    { key: 'logins', name: 'Intentos fallidos o cuenta bloqueada', icon: LucideKeyRound.icon, tone: 'teal', locked: ['app'] },
    { key: 'activated', name: 'Una empresa activó su cuenta', icon: LucideBuilding2.icon, tone: 'blue', locked: [] },
    { key: 'invitation', name: 'Una invitación venció', icon: LucideMailX.icon, tone: 'amber', locked: [] },
    { key: 'ticket', name: 'Ticket sin respuesta por más de 24 h', icon: LucideLifeBuoy.icon, tone: 'violet', locked: [] },
    { key: 'capacity', name: 'Empresa al límite de su plan', icon: LucideGauge.icon, tone: 'amber', locked: [] },
    { key: 'digest', name: 'Resumen diario · 08:00', icon: LucideChartColumn.icon, tone: 'blue', locked: [] },
  ];

  private all(): Record<string, Channels> { return this.store.value('channels') ?? {}; }
  protected of(topic: string): Channels { return this.all()[topic] ?? { app: false, push: false, email: false }; }
  protected toggle(topic: string, channel: Channel): void {
    const current = this.of(topic);
    this.store.set('channels', { ...this.all(), [topic]: { ...current, [channel]: !current[channel] } });
  }
}
