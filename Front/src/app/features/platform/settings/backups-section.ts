import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { LucideDynamicIcon, LucideInfo, LucideKeyRound, LucideLock, LucideSquareTerminal, LucideTriangleExclamationPoint } from '@lucide/angular';
import { SettingsApi, type RetentionInfo } from './settings-data';
import { SettingsStore } from './settings-store';
import { SettingCommands } from './settings-ui';

@Component({
  selector: 'nx-settings-backups',
  imports: [DatePipe, LucideDynamicIcon, SettingCommands],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  styles: `
    .ret{border-top:1px solid #f0f2f6}.r{display:grid;grid-template-columns:minmax(0,1fr) 170px;gap:12px;align-items:center;padding:10px 16px;font-size:13px}.r+.r{border-top:1px solid #f0f2f6}
    .r b{font-weight:500;display:block}.r span{font-size:12px;color:var(--mut)}.ret select{height:38px;font-size:13px}.r .fx{display:flex;gap:5px;align-items:center;justify-content:flex-end}.r .late{color:var(--a4);font-weight:500}
    @media (max-width:640px){.r{grid-template-columns:minmax(0,1fr)}.r .fx{justify-content:flex-start}}
  `,
  template: `
    <div class="b">
      @if (info(); as i) {
        @if (i.backups.overdue) {
          <p class="box a"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg><span><b>{{ i.backups.download ? 'Pasaron más de ' + i.backups.reminderDays + ' días desde la última descarga.' : 'Aún no has descargado ninguna copia.' }}</b>
            Las copias están en el mismo servidor: si se borra la instancia, se pierden. Ejecuta la orden «Descargar a tu PC».</span></p>
        }
      }
      <p class="box"><svg [lucideIcon]="icons.terminal" aria-hidden="true"></svg><span>El horario y la cantidad de copias se cambian en el servidor (contenedor <code>backup</code>). La limpieza del historial y de los espacios de prueba sí se cambia aquí.</span></p>
      <nx-setting-commands [commands]="commands" />
    </div>
    <div class="ret">
      <div class="r"><div><b>Copia de seguridad de la base</b><span>
        @if (info()?.backups?.last; as last) { Última: {{ last.at | date: 'dd/MM/yyyy HH:mm' }} · {{ last.ok ? 'correcta' : 'falló' }} · } @else if (info()) { Aún no hay copias registradas · }
        guarda base, claves y .env</span></div><span class="fx"><svg [lucideIcon]="icons.terminal" aria-hidden="true"></svg>Diaria · {{ hour() }}</span></div>
      <div class="r"><div><b>Cuántas copias conservar en el servidor</b><span>Están en el mismo servidor: si se borra la instancia, se pierden</span></div>
        <span class="fx"><svg [lucideIcon]="icons.terminal" aria-hidden="true"></svg>{{ info()?.keep ?? 7 }} copias</span></div>
      <div class="r"><div><b id="remind">Recordarme descargar una copia a mi PC</b><span [class.late]="info()?.backups?.overdue">Última descarga:
        @if (info()?.backups?.download; as d) { {{ d.at | date: 'dd/MM/yyyy HH:mm' }} · {{ ago(d.at) }} } @else { ninguna todavía }</span></div>
        <select #remind aria-labelledby="remind" (change)="store.set('reminderDays', +remind.value)">@for (o of reminders; track o[0]) { <option [value]="o[0]" [selected]="o[0] === store.value('reminderDays')">{{ o[1] }}</option> }</select></div>
      <div class="r"><div><b>Claves de cifrado</b><span>Sin ellas no se pueden leer las contraseñas guardadas. Van dentro de cada copia: guárdala en un lugar seguro</span></div><span class="fx"><svg [lucideIcon]="icons.key" aria-hidden="true"></svg>Incluidas</span></div>
      <div class="r"><div><b>Sesión de WhatsApp</b><span>No va en las copias: al restaurar hay que escanear el QR otra vez</span></div><span class="fx"><svg [lucideIcon]="icons.info" aria-hidden="true"></svg>No se respalda</span></div>
      <div class="r"><div><b>Registro de Auditoría</b><span>Inalterable; solo se recorta lo más antiguo si la cadena está íntegra</span></div><span class="fx"><svg [lucideIcon]="icons.lock" aria-hidden="true"></svg>2 años (fijo)</span></div>
      <div class="r"><div><b id="health">Historial de Estado del sistema</b><span>Muestras cada 5 min</span></div>
        <select #health aria-labelledby="health" (change)="store.set('healthDays', +health.value)">@for (d of [90, 30, 180]; track d) { <option [value]="d" [selected]="d === store.value('healthDays')">{{ d }} días</option> }</select></div>
      <div class="r"><div><b id="tests">Espacios de prueba</b><span>Se borran solos los creados por las pruebas automáticas · hoy hay {{ info()?.testSpaces ?? 0 }}</span></div>
        <select #tests aria-labelledby="tests" (change)="store.set('testSpaceDays', +tests.value)">@for (o of testDays; track o[0]) { <option [value]="o[0]" [selected]="o[0] === store.value('testSpaceDays')">{{ o[1] }}</option> }</select></div>
      <div class="r"><div><b id="archived">Empresas archivadas</b><span>Nexo no las borra: pasado este tiempo te dice cuántas puedes revisar · hoy {{ info()?.archivedDue ?? 0 }} de {{ info()?.archived ?? 0 }}</span></div>
        <select #archived aria-labelledby="archived" (change)="store.set('archivedMonths', +archived.value)">@for (o of archive; track o[0]) { <option [value]="o[0]" [selected]="o[0] === store.value('archivedMonths')">{{ o[1] }}</option> }</select></div>
    </div>
  `,
})
export class BackupsSection {
  private readonly api = inject(SettingsApi);
  protected readonly store = inject(SettingsStore);
  protected readonly icons = { terminal: LucideSquareTerminal.icon, key: LucideKeyRound.icon, info: LucideInfo.icon, lock: LucideLock.icon, warning: LucideTriangleExclamationPoint.icon };
  private readonly loaded = rxResource({ params: () => this.store.saves(), stream: () => this.api.info<RetentionInfo>('retention') });
  protected readonly info = computed(() => (this.loaded.hasValue() ? this.loaded.value() : null));
  protected readonly hour = computed(() => String(this.info()?.hour ?? 2).padStart(2, '0') + ':00');
  protected readonly reminders: [number, string][] = [[7, 'Cada semana'], [14, 'Cada 2 semanas']];
  protected readonly testDays: [number, string][] = [[1, 'Al día siguiente'], [2, 'A los 2 días'], [7, 'A los 7 días']];
  protected readonly archive: [number, string][] = [[12, 'Después de 1 año'], [6, 'Después de 6 meses']];
  protected readonly commands = [
    ['Copia ahora', 'bash ~/nexo/app/deploy/servidor/nexo.sh respaldar'],
    ['Descargar a tu PC', '.\\deploy\\servidor\\descargar-respaldo.ps1 -Servidor <IP> -Llave <.pem>'],
    ['Restaurar', 'bash ~/nexo/app/deploy/servidor/nexo.sh restaurar <archivo>'],
  ] as const;

  protected ago(date: string): string {
    const days = Math.floor((Date.now() - Date.parse(date)) / 86_400_000);
    return days < 1 ? 'hace menos de un día' : days === 1 ? 'hace 1 día' : `hace ${days} días`;
  }
}
