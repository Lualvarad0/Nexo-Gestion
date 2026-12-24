import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideBellRing, LucideCloudUpload, LucideCreditCard, LucideDynamicIcon, LucideFileText, LucideMap, LucideMessageCircle } from '@lucide/angular';
import { PasswordInput } from '../../../shared/password-input';
import { SettingsApi, type Integrations } from './settings-data';
import { SettingsStore } from './settings-store';

@Component({
  selector: 'nx-settings-integrations',
  imports: [FormsModule, LucideDynamicIcon, PasswordInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  styles: `
    .int{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:12px}.it{border:1px solid var(--line);border-radius:12px;padding:12px;display:flex;flex-direction:column;gap:8px}
    .it.wide{grid-column:1/-1}.top{display:flex;gap:10px;align-items:center}.top b{font-weight:600;font-size:13px;flex:1}.it p{margin:0;font-size:12px;color:var(--mut)}.wh.n{background:var(--n1);color:var(--mut)}
    @media (max-width:1100px){.int{grid-template-columns:1fr 1fr}} @media (max-width:640px){.int{grid-template-columns:minmax(0,1fr)}}
  `,
  template: `
    <div class="b">
      <div class="int">
        <section class="it wide" aria-labelledby="wa">
          <div class="top"><span class="tile g" aria-hidden="true"><svg [lucideIcon]="icons.whatsapp"></svg></span><b id="wa">WhatsApp</b>
            <span class="wh" [class.g]="whatsApp()?.state === 'ok'" [class.a]="whatsApp() && whatsApp()!.state !== 'ok'" role="status">{{ whatsApp()?.text ?? 'Comprobando…' }}</span>
            <button type="button" class="btn s" (click)="live.reload()">Comprobar</button></div>
          <p>Servidor Evolution (gratis). Cada empresa vincula su número con un código QR.
            @if (whatsApp()?.state === 'ok') { {{ whatsApp()!.connected }} de {{ whatsApp()!.total }} {{ whatsApp()!.total === 1 ? 'número vinculado' : 'números vinculados' }}. }</p>
          @if (editing()) {
            <div class="two">
              <label class="f">Dirección del servidor
                <input #url maxlength="200" autocapitalize="off" spellcheck="false" [value]="store.text('evolutionUrl')" (input)="store.set('evolutionUrl', url.value)" [attr.aria-invalid]="!!store.error('evolutionUrl') || null" />
                @if (store.error('evolutionUrl'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else { <small>Dentro del servidor es <code>http://evolution:8080/</code></small> }</label>
              <div class="f"><label for="evolution-key">Clave</label>
                <nx-password-input inputId="evolution-key" name="evolutionKey" autocomplete="new-password" [ngModel]="store.secret()" (ngModelChange)="store.typeSecret($event)" />
                @if (store.error('secret'); as e) { <small class="bad" role="alert">{{ e }}</small> }
                <small>{{ store.view()?.hasSecret ? 'Guardada: ' + store.view()?.secretHint + '. Escribe otra solo si quieres cambiarla.' : 'Se guarda cifrada y nunca se vuelve a mostrar completa.' }}</small></div>
            </div>
            <small>Debe ser la misma clave que usa Evolution en el servidor (<code>EVOLUTION_API_KEY</code>). Al cambiarla, los números ya vinculados se actualizan solos.</small>
          } @else { <button type="button" class="btn s start" (click)="editing.set(true)">Configurar servidor</button> }
        </section>
        <section class="it" aria-labelledby="push"><div class="top"><span class="tile v" aria-hidden="true"><svg [lucideIcon]="icons.push"></svg></span><b id="push">Notificaciones push</b>
            @if (push(); as p) { <span class="wh" [class.g]="p.configured" [class.a]="!p.configured">{{ p.configured ? 'Activo' : 'Sin claves' }}</span> }</div>
          <p>@if (push(); as p) { {{ p.configured ? 'Claves VAPID configuradas' : 'Faltan las claves VAPID en el servidor' }} · {{ p.subscriptions }} {{ p.subscriptions === 1 ? 'suscripción' : 'suscripciones' }}. }
            Las claves se definen en el servidor: cambiarlas desconectaría todos los equipos.</p></section>
        <section class="it" aria-labelledby="maps"><div class="top"><span class="tile t" aria-hidden="true"><svg [lucideIcon]="icons.map"></svg></span><b id="maps">Mapas</b><span class="wh g">Activo</span></div>
          <p>OpenFreeMap · estilo Liberty, sin clave.</p></section>
        @for (s of soon; track s.name) {
          <section class="it" [attr.aria-label]="s.name"><div class="top"><span class="tile" aria-hidden="true"><svg [lucideIcon]="s.icon"></svg></span><b>{{ s.name }}</b><span class="wh n">Próximamente</span></div><p>{{ s.text }}</p></section>
        }
      </div>
      <p class="box a"><span>Hoy las copias solo están en el servidor de AWS. Descarga una a tu PC cada semana.</span></p>
    </div>
  `,
})
export class IntegrationsSection {
  private readonly api = inject(SettingsApi);
  protected readonly store = inject(SettingsStore);
  protected readonly icons = { whatsapp: LucideMessageCircle.icon, push: LucideBellRing.icon, map: LucideMap.icon };
  protected readonly editing = signal(false);
  protected readonly live = rxResource({ params: () => this.store.saves(), stream: () => this.api.info<Integrations>('integrations') });
  protected readonly whatsApp = computed(() => (this.live.hasValue() && !this.live.isLoading() ? this.live.value().whatsApp : null));
  protected readonly push = computed(() => (this.live.hasValue() ? this.live.value().push : null));
  protected readonly soon = [
    { name: 'Facturación SRI', text: 'Facturas electrónicas a las empresas por su plan.', icon: LucideFileText.icon },
    { name: 'Cobros en línea', text: 'Para que las empresas paguen su plan con tarjeta o transferencia.', icon: LucideCreditCard.icon },
    { name: 'Copias fuera del servidor', text: 'Guardar las copias de seguridad en otro lugar (S3, Drive…).', icon: LucideCloudUpload.icon },
  ];
}
