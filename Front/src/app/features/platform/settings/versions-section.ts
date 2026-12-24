import { formatDate } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SettingsApi, type DomainInfo, type VersionsInfo } from './settings-data';
import { SettingCommands, SettingFacts, type Fact } from './settings-ui';

const when = (date: string) => formatDate(date, 'dd/MM/yyyy HH:mm', 'es-EC', '-0500');
const name = (v: { version: string; commit: string | null }) => `v${v.version}` + (v.commit ? ` · ${v.commit}` : '');

@Component({
  selector: 'nx-settings-versions',
  imports: [SettingCommands, SettingFacts],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <div class="b">
      <nx-setting-facts [facts]="facts()" />
      @if (older().length) {
        <div><h3 class="sub">Versiones anteriores</h3><nx-setting-facts [facts]="older()" /></div>
      }
      <nx-setting-commands title="Publicar o revisar" [commands]="commands()">
        <small>Sube el último commit local, no tu <code>.env</code>. La versión anterior queda en <code>~/nexo/app.anterior</code>; volver a ella solo es seguro si la nueva no trajo migraciones.</small>
      </nx-setting-commands>
    </div>
  `,
})
export class VersionsSection {
  private readonly api = inject(SettingsApi);
  private readonly info = rxResource({ stream: () => this.api.info<VersionsInfo>('versions') });
  private readonly domain = rxResource({ stream: () => this.api.info<DomainInfo>('domain') });
  private readonly data = computed(() => (this.info.hasValue() ? this.info.value() : null));
  protected readonly facts = computed<Fact[]>(() => {
    const v = this.data();
    return [
      { label: 'Versión desplegada', value: v && name(v) }, { label: 'Publicada', value: v?.deployedAt && when(v.deployedAt) },
      { label: 'Versión anterior', value: v && (v.previous[0] ? name(v.previous[0]) : 'Es la primera registrada') },
    ];
  });
  protected readonly older = computed<Fact[]>(() => (this.data()?.previous ?? []).map((p) => ({ label: 'Desde el ' + when(p.at), value: name(p) })));
  protected readonly commands = computed(() => [
    ['Publicar (desde tu PC)', `.\\deploy\\servidor\\subir.ps1 -Servidor <IP> -Llave <.pem> -Dominio ${this.domain.hasValue() && this.domain.value().https ? this.domain.value().host : '<dominio>'}`],
    ['Ver estado', 'bash ~/nexo/app/deploy/servidor/nexo.sh estado'], ['Ver registros', 'bash ~/nexo/app/deploy/servidor/nexo.sh registros api'],
  ] as const);
}
