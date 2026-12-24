import { formatNumber } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SettingsApi, type DatabaseInfo } from './settings-data';
import { SettingCommands, SettingFacts, type Fact } from './settings-ui';

@Component({
  selector: 'nx-settings-database',
  imports: [SettingCommands, SettingFacts],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  styles: `ul.needs{margin:0;list-style:disc;padding-left:18px;font-size:13px;display:grid;gap:4px}`,
  template: `
    <div class="b">
      <nx-setting-facts [facts]="facts()" />
      <nx-setting-commands title="Mudarla a otro proveedor" [commands]="commands"><small>Nexo queda fuera de servicio mientras copia. La base actual no se borra.</small></nx-setting-commands>
      <div><h3 class="sub">El proveedor nuevo necesita</h3>
        <ul class="needs"><li>PostgreSQL 18</li><li>Conexión directa, no solo pooler</li><li>Un usuario con <code>CREATEROLE</code> y <code>BYPASSRLS</code></li><li>Que no se suspenda por inactividad</li></ul></div>
    </div>
  `,
})
export class DatabaseSection {
  private readonly api = inject(SettingsApi);
  private readonly info = rxResource({ stream: () => this.api.info<DatabaseInfo>('database') });
  protected readonly facts = computed<Fact[]>(() => {
    const d = this.info.hasValue() ? this.info.value() : null;
    return [
      { label: 'Motor', value: d && `PostgreSQL ${d.version}` },
      { label: 'Dónde', value: d?.location },
      { label: 'Tamaño', value: d && `${formatNumber(d.sizeMb, 'es-EC', '1.1-1')} MB` },
      { label: 'Migraciones', value: d && `${d.migrations} de ${d.migrations + d.pending}`, tone: d?.pending ? 'warn' : undefined },
      { label: 'Conexiones', value: d && `${d.connections} de ${d.maxConnections}`, tone: d && d.connections / d.maxConnections > 0.8 ? 'warn' : undefined },
      { label: 'Aislamiento', value: d && (d.rlsActive ? `RLS por empresa · ${d.rlsTables} tablas` : 'RLS sin efecto: revisa el rol nexo_app'), tone: d && !d.rlsActive ? 'warn' : undefined },
    ];
  });
  protected readonly commands = [['En el servidor', 'bash ~/nexo/app/deploy/servidor/nexo.sh mudar-bd']] as const;
}
