import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideCircleCheck, LucideCircleDashed, LucideCircleX, LucideDynamicIcon, LucideGlobe, LucideInfo, LucideMails, LucidePlug, LucideSend, LucideTriangleExclamationPoint } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import type { ApiError } from '../../../api/core';
import { Modal } from '../../../shared/modal';
import { PasswordInput } from '../../../shared/password-input';
import { Toaster } from '../../../shared/toaster';
import { SettingsApi, type DomainRecords, type MailInfo } from './settings-data';
import { SettingsStore } from './settings-store';

@Component({
  selector: 'nx-settings-mail',
  imports: [FormsModule, LucideDynamicIcon, Modal, PasswordInput, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  styles: `
    .dns{list-style:none;margin:0 0 6px;padding:0;font-size:13px;border:1px solid var(--line);border-radius:10px}.dns li{display:flex;gap:10px;align-items:flex-start;padding:8px 12px}.dns li+li{border-top:1px solid #f0f2f6}
    .dns b{font-weight:500;flex:0 0 56px}.dns span{color:var(--mut);overflow-wrap:anywhere}.dns svg{font-size:16px;margin-top:2px;color:var(--mut)}.dns .ok svg{color:var(--g3)}.dns .warn svg{color:var(--a3)}.dns .missing svg{color:var(--r3)}
    .out{margin:0;font-size:13px;color:var(--g4)}.out.bad{color:#be123c}
  `,
  template: `
    <div class="b">
      @if (info.hasValue()) {
        @let i = info.value();
        @if (i.test) {
          <p class="box a"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg><span><b>Los correos no le llegan a nadie.</b> El servidor actual es Mailpit, un buzón de pruebas.
            {{ i.production ? 'Configura un proveedor real antes de invitar a la primera empresa.' : 'En este entorno de pruebas es lo esperado.' }}</span></p>
        }
        <p class="box"><svg [lucideIcon]="icons.info" aria-hidden="true"></svg>
          @if (i.source === 'server') {
            <span>Hoy estos valores vienen de <code>EMAIL_*</code> en <code>~/nexo/.env</code>. Al guardar aquí, Nexo usa estos y el <code>.env</code> queda solo como respaldo. <b>AWS bloquea el puerto 25</b>: usa 587 con STARTTLS.</span>
          } @else {
            <span>Nexo usa los valores guardados aquí. En <code>~/nexo/.env</code> queda <code>{{ i.serverHost }}</code> como respaldo. <button type="button" class="link" (click)="openReset()">Volver a los valores del servidor</button></span>
          }</p>
      }
      <label class="f">Proveedor
        <select #provider (change)="choose(provider.value)">@for (p of presets(); track p.key) { <option [value]="p.key" [selected]="p.key === store.text('provider')">{{ p.name }}</option> }</select></label>
      <div class="three">
        <label class="f">Servidor
          <input #host maxlength="200" autocapitalize="off" spellcheck="false" placeholder="smtp.ejemplo.com" [value]="store.text('host')" (input)="store.set('host', host.value)" [attr.aria-invalid]="!!store.error('host') || null" />
          @if (store.error('host'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else if (store.text('provider') === 'ses') { <small>Cambia la región si tu cuenta de SES está en otra.</small> }</label>
        <label class="f">Puerto
          <input #port inputmode="numeric" maxlength="5" [value]="store.text('port')" (input)="store.set('port', number(port.value))" [attr.aria-invalid]="!!store.error('port') || null" />
          @if (store.error('port'); as e) { <small class="bad" role="alert">{{ e }}</small> }</label>
        <label class="f">Cifrado
          <select #tls (change)="store.set('security', tls.value)">@for (t of ciphers; track t[0]) { <option [value]="t[0]" [selected]="t[0] === store.text('security')">{{ t[1] }}</option> }</select></label>
      </div>
      @if (store.value('port') === 25) {
        <p class="box a" role="alert"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg><span><b>AWS bloquea el puerto 25.</b> Los correos no saldrían. <button type="button" class="link" (click)="use587()">Usar 587 con STARTTLS</button></span></p>
      }
      @if (store.text('security') === 'None' && !local()) {
        <p class="box a" role="alert"><svg [lucideIcon]="icons.warning" aria-hidden="true"></svg><span>Sin cifrado, la clave y los correos viajan a la vista. Usa STARTTLS o SSL/TLS.</span></p>
      }
      <div class="two">
        <label class="f">Usuario
          <input #user maxlength="200" autocomplete="off" autocapitalize="off" spellcheck="false" placeholder="Usuario del proveedor" [value]="store.text('userName')" (input)="store.set('userName', user.value)" [attr.aria-invalid]="!!store.error('userName') || null" /></label>
        <div class="f"><label for="mail-key">Contraseña o clave</label>
          <nx-password-input inputId="mail-key" name="mailKey" autocomplete="new-password" [ngModel]="store.secret()" (ngModelChange)="store.typeSecret($event)" />
          @if (store.error('secret'); as e) { <small class="bad" role="alert">{{ e }}</small> }
          <small>{{ store.view()?.hasSecret ? 'Guardada: ' + store.view()?.secretHint + '. Escribe otra solo si quieres cambiarla.' : 'Se guarda cifrada y nunca se vuelve a mostrar completa.' }}</small></div>
      </div>
      <div class="two">
        <label class="f">Nombre del remitente
          <input #from maxlength="80" [value]="store.text('fromName')" (input)="store.set('fromName', from.value)" [attr.aria-invalid]="!!store.error('fromName') || null" />
          @if (store.error('fromName'); as e) { <small class="bad" role="alert">{{ e }}</small> }</label>
        <label class="f">Correo del remitente
          <input #address type="email" maxlength="200" placeholder="no-responder@midominio.com" [value]="store.text('fromAddress')" (input)="store.set('fromAddress', address.value)" [attr.aria-invalid]="!!store.error('fromAddress') || null" />
          @if (store.error('fromAddress'); as e) { <small class="bad" role="alert">{{ e }}</small> }</label>
        <label class="f">Responder a
          <input #reply type="email" maxlength="200" placeholder="soporte@midominio.com" [value]="store.text('replyTo')" (input)="store.set('replyTo', reply.value)" [attr.aria-invalid]="!!store.error('replyTo') || null" />
          @if (store.error('replyTo'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else { <small>Vacío: responden al remitente.</small> }</label>
        <label class="f">Nombre del registro DKIM
          <input #dkim maxlength="63" autocapitalize="off" spellcheck="false" placeholder="Lo da tu proveedor" [value]="store.text('dkimSelector')" (input)="store.set('dkimSelector', dkim.value)" [attr.aria-invalid]="!!store.error('dkimSelector') || null" />
          @if (store.error('dkimSelector'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else { <small>Solo si «Comprobar dominio» no lo encuentra.</small> }</label>
      </div>
      <div><h3 class="sub">Verificación del dominio {{ checked()?.domain ?? domain() }}</h3>
        <ul class="dns" aria-live="polite">
          @for (r of records(); track r.name) { <li [class]="r.state"><svg [lucideIcon]="stateIcon[r.state]" aria-hidden="true"></svg><b>{{ r.name }}</b><span>{{ r.detail }}</span></li> }
        </ul><small>Sin estos registros, Gmail y Outlook pueden mandar tus correos a spam.</small></div>
      @if (result(); as r) { <p class="out" [class.bad]="!r.ok" role="status">{{ r.text }}</p> }
      <div class="acts">
        <button type="button" class="btn s" [disabled]="!!busy()" (click)="run('connection')"><svg [lucideIcon]="icons.plug" aria-hidden="true"></svg>{{ busy() === 'connection' ? 'Probando…' : 'Probar conexión' }}</button>
        <button type="button" class="btn s" [disabled]="!!busy()" (click)="run('test')"><svg [lucideIcon]="icons.send" aria-hidden="true"></svg>{{ busy() === 'test' ? 'Enviando…' : 'Enviarme un correo de prueba' }}</button>
        <button type="button" class="btn s" [disabled]="!!busy()" (click)="check()"><svg [lucideIcon]="icons.globe" aria-hidden="true"></svg>{{ busy() === 'domain' ? 'Comprobando…' : 'Comprobar dominio' }}</button>
        <a class="btn s end" routerLink="/plataforma/correos"><svg [lucideIcon]="icons.mails" aria-hidden="true"></svg>Correos y mensajes</a>
      </div>
    </div>
    @if (resetting()) {
      <nx-modal title="Volver a los valores del servidor" subtitle="Se borra lo guardado aquí, también la clave, y Nexo vuelve a usar EMAIL_* del .env." (closed)="resetting.set(false)">
        <form id="reset-mail" (ngSubmit)="reset()"><div class="field"><label for="reset-password">Tu contraseña</label>
          <nx-password-input inputId="reset-password" name="password" autocomplete="current-password" [(ngModel)]="password" />
          @if (resetError()) { <span class="field-error" role="alert">{{ resetError() }}</span> }</div></form>
        <ng-container footer><button type="button" class="btn" (click)="resetting.set(false)">Cancelar</button>
          <button type="submit" form="reset-mail" class="btn p" [disabled]="!password() || !!busy()">Volver al servidor</button></ng-container>
      </nx-modal>
    }
  `,
})
export class MailSection {
  private readonly api = inject(SettingsApi);
  private readonly toaster = inject(Toaster);
  protected readonly store = inject(SettingsStore);
  protected readonly icons = {
    warning: LucideTriangleExclamationPoint.icon, info: LucideInfo.icon, plug: LucidePlug.icon, send: LucideSend.icon, globe: LucideGlobe.icon, mails: LucideMails.icon,
  };
  protected readonly stateIcon = { ok: LucideCircleCheck.icon, warn: LucideTriangleExclamationPoint.icon, missing: LucideCircleX.icon, unknown: LucideCircleDashed.icon };
  protected readonly ciphers = [['StartTls', 'STARTTLS'], ['SslOnConnect', 'SSL/TLS'], ['None', 'Ninguno']];
  protected readonly info = rxResource({ params: () => this.store.saves(), stream: () => this.api.info<MailInfo>('mail') });
  protected readonly presets = linkedSignal<MailInfo['presets'] | undefined, MailInfo['presets']>({
    source: () => (this.info.hasValue() ? this.info.value().presets : undefined), computation: (value, previous) => value ?? previous?.value ?? [],
  });
  protected readonly busy = signal('');
  protected readonly result = signal<{ ok: boolean; text: string } | null>(null);
  protected readonly domain = computed(() => this.store.text('fromAddress').split('@')[1] ?? '');
  protected readonly checked = signal<DomainRecords | null>(null);
  protected readonly records = computed(() => this.checked()?.records ?? ['SPF', 'DKIM', 'DMARC'].map((name) => ({ name, state: 'unknown' as const, detail: 'sin comprobar' })));
  protected readonly local = computed(() => ['mailpit', 'localhost', '127.0.0.1'].includes(this.store.text('host').trim().toLowerCase()));
  protected readonly resetting = signal(false);
  protected readonly password = signal('');
  protected readonly resetError = signal('');

  protected number(text: string): number { return Number(text.replace(/\D/g, '')) || 0; }

  protected choose(key: string): void {
    this.store.set('provider', key);
    const preset = this.presets().find((p) => p.key === key);
    if (!preset?.host) return;
    this.store.set('host', preset.host);
    this.store.set('port', preset.port);
    this.store.set('security', preset.security);
  }

  protected use587(): void {
    this.store.set('port', 587);
    this.store.set('security', 'StartTls');
  }

  protected async run(action: 'connection' | 'test'): Promise<void> {
    await this.attempt(action, async () => {
      const { text } = await firstValueFrom(this.api.tryMail<{ text: string }>(action, this.store.draft(), this.store.secret() || null));
      this.result.set({ ok: true, text });
    });
  }

  protected async check(): Promise<void> {
    await this.attempt('domain', async () => this.checked.set(await firstValueFrom(this.api.tryMail<DomainRecords>('domain', this.store.draft(), null))));
  }

  protected openReset(): void {
    this.password.set('');
    this.resetError.set('');
    this.resetting.set(true);
  }

  protected async reset(): Promise<void> {
    this.busy.set('reset');
    try {
      await this.store.reset(this.password());
      this.resetting.set(false);
      this.toaster.show('Nexo vuelve a usar los valores del servidor.');
    } catch (e) {
      this.resetError.set((e as ApiError).message);
    } finally {
      this.busy.set('');
    }
  }

  private async attempt(name: string, action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(name);
    this.result.set(null);
    try {
      await action();
    } catch (e) {
      const error = e as ApiError;
      if (Object.keys(error.errors ?? {}).length) this.store.errors.set(error.errors);
      this.result.set({ ok: false, text: error.message });
    } finally {
      this.busy.set('');
    }
  }
}
