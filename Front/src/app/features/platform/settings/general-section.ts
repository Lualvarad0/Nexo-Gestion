import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { SettingsApi, type DomainInfo } from './settings-data';
import { SettingsStore } from './settings-store';

@Component({
  selector: 'nx-settings-general',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  template: `
    <div class="b">
      <div class="two">
        <label class="f">Nombre de la plataforma
          <input #name maxlength="40" [value]="store.text('name')" (input)="store.set('name', name.value)" [attr.aria-invalid]="!!store.error('name') || null" />
          @if (store.error('name'); as e) { <small class="bad" role="alert">{{ e }}</small> }</label>
        <div class="f"><label for="web">Dirección web</label>
          <input id="web" readonly [value]="domain.hasValue() ? domain.value().host : ''" />
          <small>Se cambia con <code>cambiar-dominio.ps1</code> (ver <a routerLink="/plataforma/configuracion/dominio">Dominio y HTTPS</a>). Se usa en los enlaces de los correos.</small></div>
      </div>
      <div class="two">
        <label class="f">Correo de soporte
          <input #mail type="email" maxlength="200" [value]="store.text('supportEmail')" (input)="store.set('supportEmail', mail.value)" [attr.aria-invalid]="!!store.error('supportEmail') || null" />
          @if (store.error('supportEmail'); as e) { <small class="bad" role="alert">{{ e }}</small> }</label>
        <label class="f">WhatsApp de soporte
          <span class="pre"><span>+593</span><input #phone type="tel" inputmode="tel" maxlength="20" placeholder="99 999 9999" [value]="local()" (input)="store.set('supportWhatsApp', phone.value)"
            [attr.aria-invalid]="!!store.error('supportWhatsApp') || null" /></span>
          @if (store.error('supportWhatsApp'); as e) { <small class="bad" role="alert">{{ e }}</small> } @else { <small>Aparece en la pantalla de acceso. Vacío: no se muestra.</small> }</label>
      </div>
      <div class="two">
        <label class="f">Zona horaria por defecto
          <select #zone (change)="store.set('timeZone', zone.value)">@for (z of zones; track z[0]) { <option [value]="z[0]" [selected]="z[0] === store.text('timeZone')">{{ z[1] }}</option> }</select>
          <small>Con ella nacen las empresas nuevas. Las que ya existen no cambian.</small></label>
        <label class="f">Moneda por defecto
          <select #money (change)="store.set('currency', money.value)">@for (c of currencies; track c[0]) { <option [value]="c[0]" [selected]="c[0] === store.text('currency')">{{ c[1] }}</option> }</select></label>
      </div>
    </div>
  `,
})
export class GeneralSection {
  private readonly api = inject(SettingsApi);
  protected readonly store = inject(SettingsStore);
  protected readonly domain = rxResource({ stream: () => this.api.info<DomainInfo>('domain') });
  protected readonly zones = [['America/Guayaquil', 'Ecuador continental (UTC−5)'], ['Pacific/Galapagos', 'Galápagos (UTC−6)'], ['America/Bogota', 'Colombia (UTC−5)'], ['America/Lima', 'Perú (UTC−5)']];
  protected readonly currencies = [['USD', 'Dólar (USD) · $1.250,50'], ['COP', 'Peso colombiano (COP)'], ['PEN', 'Sol peruano (PEN)']];
  protected local(): string { return this.store.text('supportWhatsApp').replace(/^\+593/, ''); }
}
