import { A11yModule } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { LucideBuildingComplex, LucideCopy, LucideDynamicIcon, LucideFingerprintPattern, LucideGlobe, LucideHash, LucideLock, LucideMonitor, LucideUserRound, LucideX } from '@lucide/angular';
import { Toaster } from '../../../shared/toaster';
import { AuditApi, dateOf, iconOf, lookOf, resultTone, timeOf } from './audit-data';

/** Panel lateral con el antes y el después, y el contexto de un registro. */
@Component({
  selector: 'nx-audit-detail',
  imports: [A11yModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./audit-base.css', './audit-detail.css'],
  host: { '(document:keydown.escape)': 'closed.emit()' },
  template: `
    <button class="scrim" type="button" tabindex="-1" aria-label="Cerrar detalle" (click)="closed.emit()"></button>
    <aside class="drw" role="dialog" aria-modal="true" aria-labelledby="aud-title" cdkTrapFocus cdkTrapFocusAutoCapture>
      @if (data.hasValue() && data.value(); as d) {
        <header>
          <span [class]="'tile ' + look(d.item.category).tone"><svg [lucideIcon]="icon(d.item)" aria-hidden="true"></svg></span>
          <div><h3 id="aud-title">{{ d.item.person }} {{ d.item.verb }} {{ d.item.object }}</h3>
            <p>{{ date(d.item.at) }} · {{ time(d.item.at) }} · <span [class]="'pill ' + tone(d.item.result)">{{ d.item.result }}</span></p></div>
          <button class="x" type="button" aria-label="Cerrar" (click)="closed.emit()"><svg [lucideIcon]="icons.close" aria-hidden="true"></svg></button>
        </header>
        <div class="db">
          @if (d.item.reason) { <section><h4>Motivo</h4><p class="hint reason">{{ d.item.reason }}</p></section> }
          @if (d.changes.length) {
            <section><h4>Qué cambió</h4>
              <table class="diff">
                <thead><tr><th scope="col">Campo</th><th scope="col">Antes</th><th scope="col">Después</th></tr></thead>
                <tbody>@for (c of d.changes; track $index) {
                  <tr><td>{{ c.field }}</td><td [class.old]="c.before">{{ c.before || '—' }}</td><td class="new">{{ c.after || '—' }}</td></tr>
                }</tbody>
              </table>
            </section>
          }
          <section><h4>Contexto</h4>
            <dl>
              <dt><svg [lucideIcon]="icons.user" aria-hidden="true"></svg>Persona</dt><dd>{{ d.item.action === 'login.failed' ? 'Sin identificar' : d.item.person }}</dd>
              <dt><svg [lucideIcon]="icons.building" aria-hidden="true"></svg>Empresa</dt><dd>{{ d.item.companyName ?? '— (plataforma)' }}</dd>
              @if (d.firstAttemptAt) { <dt><svg [lucideIcon]="icons.lock" aria-hidden="true"></svg>Intentos</dt><dd>{{ d.item.attempts }} seguidos, desde las {{ time(d.firstAttemptAt) }}</dd> }
              <dt><svg [lucideIcon]="icons.globe" aria-hidden="true"></svg>IP</dt><dd>{{ d.item.ip ?? '—' }}</dd>
              <dt><svg [lucideIcon]="icons.monitor" aria-hidden="true"></svg>Dispositivo</dt><dd>{{ d.item.device ?? (d.item.automatic ? 'Tarea programada' : 'No registrado') }}</dd>
              <dt><svg [lucideIcon]="icons.hash" aria-hidden="true"></svg>Identificador</dt><dd><code>{{ d.item.id }}</code></dd>
              <dt><svg [lucideIcon]="icons.print" aria-hidden="true"></svg>Huella</dt>
              <dd>@if (d.seal; as s) {
                <code [title]="s.hash">sha256 · {{ s.hash.slice(0, 4) }}…{{ s.hash.slice(-4) }}</code>
                <span class="pill" [class.g]="s.intact" [class.r]="!s.intact">{{ s.intact ? 'Íntegra' : 'Alterada' }}</span>
              } @else { <span class="pill r">Sin huella</span> }</dd>
            </dl>
          </section>
          <p class="hint"><svg [lucideIcon]="icons.lock" aria-hidden="true"></svg> Los registros no se pueden editar ni borrar, ni siquiera desde la plataforma.</p>
        </div>
        <footer>
          <button class="btn s" type="button" (click)="copy(d.item.id)"><svg [lucideIcon]="icons.copy" aria-hidden="true"></svg>Copiar identificador</button>
          @if (d.item.companyId; as company) { <button class="link" type="button" (click)="companyPicked.emit(company)">Ver todo lo de esta empresa →</button> }
        </footer>
      } @else {
        <header><h3 id="aud-title">Detalle del registro</h3><button class="x" type="button" aria-label="Cerrar" (click)="closed.emit()"><svg [lucideIcon]="icons.close" aria-hidden="true"></svg></button></header>
        <div class="db" role="status">{{ data.error() ? 'No pudimos cargar este registro.' : 'Cargando…' }}
          @if (data.error()) { <button class="btn s" type="button" (click)="data.reload()">Reintentar</button> }</div>
      }
    </aside>
  `,
})
export class AuditDetail {
  private readonly api = inject(AuditApi);
  private readonly toaster = inject(Toaster);
  readonly entry = input.required<string>();
  readonly closed = output<void>();
  readonly companyPicked = output<string>();
  protected readonly data = rxResource({ params: () => this.entry(), stream: ({ params }) => this.api.detail(params) });
  protected readonly icons = {
    close: LucideX.icon, user: LucideUserRound.icon, building: LucideBuildingComplex.icon, lock: LucideLock.icon, globe: LucideGlobe.icon,
    monitor: LucideMonitor.icon, hash: LucideHash.icon, print: LucideFingerprintPattern.icon, copy: LucideCopy.icon,
  };
  protected readonly look = lookOf;
  protected readonly icon = iconOf;
  protected readonly tone = resultTone;
  protected readonly date = dateOf;
  protected readonly time = timeOf;

  protected async copy(id: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(id);
      this.toaster.show('Identificador copiado');
    } catch {
      this.toaster.show('El navegador no permitió copiar. Selecciona el identificador y cópialo a mano.', 'err');
    }
  }
}
