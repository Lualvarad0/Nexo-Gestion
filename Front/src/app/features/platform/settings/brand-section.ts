import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { LucideDynamicIcon, LucideUpload } from '@lucide/angular';
import { PlatformBrand } from '../../../core/platform-brand';
import { SettingsStore } from './settings-store';
import { SettingSwitch } from './settings-ui';

const SIDE = 256;

@Component({
  selector: 'nx-settings-brand',
  imports: [LucideDynamicIcon, SettingSwitch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css'],
  styles: `
    .cols{display:grid;grid-template-columns:minmax(0,1fr) 300px;gap:20px;align-items:start}.form{display:flex;flex-direction:column;gap:16px}
    .logo{display:flex;gap:10px;align-items:center;flex-wrap:wrap}.mark{width:48px;height:48px;border-radius:12px;background:#14204a;color:#fff;display:grid;place-items:center;font-weight:700;font-size:20px;overflow:hidden}
    .mark img,.t img{width:100%;height:100%;object-fit:contain}.mark.img{background:#fff;border:1px solid var(--line)}
    .colors{display:flex;gap:10px}.colors button{width:36px;height:36px;border-radius:10px;border:3px solid #fff;box-shadow:0 0 0 1px #cfd5e2}.colors button[aria-checked=true]{box-shadow:0 0 0 2px var(--ink)}
    .mail{border:1px solid var(--line);border-radius:12px;overflow:hidden;font-size:12px}.t{padding:12px;color:#fff;display:flex;gap:8px;align-items:center;font-weight:600}
    .t span{width:24px;height:24px;border-radius:7px;background:#fff;color:#14204a;display:grid;place-items:center;font-weight:700;overflow:hidden}
    .c{padding:12px}.c b{display:block;font-size:14px;margin-bottom:4px}.c p{margin:0 0 8px;color:var(--mut)}.go{display:block;text-align:center;color:#fff;border-radius:8px;padding:8px;font-weight:600}
    .ft{padding:8px 12px;border-top:1px solid var(--line);color:var(--mut);font-size:11px;overflow-wrap:anywhere}h3{margin:0 0 6px;font:500 13px Inter,system-ui,sans-serif}
    @media (max-width:900px){.cols{grid-template-columns:minmax(0,1fr)}}
  `,
  template: `
    <div class="b"><div class="cols">
      <div class="form">
        <div><span class="lb" id="logo-l">Logo</span>
          <div class="logo" role="group" aria-labelledby="logo-l">
            <span class="mark" [class.img]="logo()">@if (logo(); as src) { <img [src]="src" alt="Logo actual" /> } @else { N }</span>
            <input #file type="file" accept="image/svg+xml,image/png" hidden (change)="pick(file)" />
            <button type="button" class="btn s" (click)="file.click()"><svg [lucideIcon]="upload" aria-hidden="true"></svg>Subir logo</button>
            @if (logo()) { <button type="button" class="btn s" (click)="store.set('logo', '')">Quitar</button> }
            <small>SVG o PNG cuadrado</small>
          </div>
          @if (problem() || store.error('logo'); as e) { <small class="bad" role="alert">{{ e }}</small> }
        </div>
        <div><span class="lb" id="color-l">Color principal</span>
          <div class="colors" role="radiogroup" aria-labelledby="color-l">
            @for (c of colors; track c[0]) { <button type="button" role="radio" [style.background]="c[0]" [attr.aria-checked]="c[0] === color()" [attr.aria-label]="c[1]" [title]="c[1]" (click)="store.set('color', c[0])"></button> }
          </div></div>
        <label class="f">Pie legal de los correos
          <input #foot maxlength="160" [value]="store.text('footer')" (input)="store.set('footer', foot.value)" [attr.aria-invalid]="!!store.error('footer') || null" />
          @if (store.error('footer'); as e) { <small class="bad" role="alert">{{ e }}</small> }</label>
        <nx-setting-switch label="Mostrar «Desarrollado por Cornerstone Develop»" hint="En el menú lateral, la pantalla de acceso y los portales de seguimiento"
          [on]="store.value('showDeveloper')" (changed)="store.set('showDeveloper', $event)" />
      </div>
      <div><h3>Vista previa del correo</h3>
        <div class="mail">
          <div class="t" [style.background]="'linear-gradient(120deg,#14204a,' + color() + ')'"><span>@if (logo(); as src) { <img [src]="src" alt="" /> } @else { N }</span>{{ brand.value().name }}</div>
          <div class="c"><b>Hola Hernán, tu espacio está listo</b><p>Activa tu cuenta para elegir tu contraseña.</p><span class="go" [style.background]="color()">Activar mi cuenta</span></div>
          <div class="ft">{{ store.text('footer') }}</div>
        </div></div>
    </div></div>
  `,
})
export class BrandSection {
  protected readonly store = inject(SettingsStore);
  protected readonly brand = inject(PlatformBrand);
  protected readonly upload = LucideUpload.icon;
  protected readonly colors = [['#2563eb', 'Azul Nexo'], ['#14204a', 'Azul marino'], ['#7c3aed', 'Violeta'], ['#0d9488', 'Verde azulado'], ['#e11d48', 'Rojo']];
  protected readonly color = computed(() => this.store.text('color'));
  protected readonly logo = computed(() => { const data = this.store.text('logo'); return data && 'data:image/png;base64,' + data; });
  protected readonly problem = signal('');

  protected async pick(input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.problem.set('');
    try {
      this.store.set('logo', await squarePng(file));
    } catch (e) {
      this.problem.set((e as Error).message);
    }
  }
}

/** Los correos no muestran SVG: cualquier logo se guarda como PNG de 256 px. */
async function squarePng(file: File): Promise<string> {
  if (!['image/svg+xml', 'image/png'].includes(file.type)) throw new Error('Elige un archivo SVG o PNG.');
  if (file.size > 2_000_000) throw new Error('El archivo pesa más de 2 MB.');
  const url = URL.createObjectURL(file);
  try {
    const image = new Image();
    image.src = url;
    await image.decode().catch(() => { throw new Error('No se pudo leer la imagen.'); });
    const [width, height] = [image.naturalWidth || SIDE, image.naturalHeight || SIDE];
    if (Math.abs(width - height) > Math.max(width, height) * 0.02) throw new Error('El logo debe ser cuadrado.');
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = SIDE;
    canvas.getContext('2d')!.drawImage(image, 0, 0, SIDE, SIDE);
    return canvas.toDataURL('image/png').split(',')[1];
  } finally {
    URL.revokeObjectURL(url);
  }
}
