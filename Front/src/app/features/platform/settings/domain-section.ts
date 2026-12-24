import { formatDate } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SettingsApi, type DomainInfo } from './settings-data';
import { SettingCommands, SettingFacts, type Fact } from './settings-ui';

@Component({
  selector: 'nx-settings-domain',
  imports: [SettingCommands, SettingFacts],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <div class="b">
      <nx-setting-facts [facts]="facts()" />
      <nx-setting-commands title="Para cambiar la dirección" [commands]="commands">
        <small>Comprueba el DNS, pide el certificado y cambia los enlaces de los correos. La dirección anterior redirige a la nueva. Si cambias <code>PUBLIC_HOST</code> a mano y no coincide, Nexo responde error 400.</small>
      </nx-setting-commands>
    </div>
  `,
})
export class DomainSection {
  private readonly api = inject(SettingsApi);
  private readonly info = rxResource({ stream: () => this.api.info<DomainInfo>('domain') });
  protected readonly facts = computed<Fact[]>(() => {
    const d = this.info.hasValue() ? this.info.value() : null;
    const days = d?.certificateExpiresAt ? (Date.parse(d.certificateExpiresAt) - Date.now()) / 86_400_000 : null;
    return [
      { label: 'Dirección actual', value: d?.host },
      { label: 'IP pública', value: d?.ip },
      { label: 'Certificado', tone: days !== null && days < 15 ? 'warn' : undefined,
        value: d?.certificateExpiresAt ? `Caddy · se renueva solo · vence ${formatDate(d.certificateExpiresAt, 'dd/MM/yyyy', 'es-EC', '-0500')}` : d && !d.https ? 'Sin HTTPS en este entorno' : null },
    ];
  });
  protected readonly commands = [
    ['1. Crea el registro A en tu DNS', 'nexo.midominio.com → IP elástica (Cloudflare: Solo DNS)'],
    ['2. Ejecuta en tu PC', '.\\deploy\\servidor\\cambiar-dominio.ps1 -Servidor <IP> -Llave <.pem> -Dominio nexo.midominio.com'],
  ] as const;
}
