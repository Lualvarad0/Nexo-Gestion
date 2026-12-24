import { DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PlatformBrand } from '../../core/platform-brand';
import { Modal } from '../../shared/modal';

/** Ayuda del superadministrador: atajos y a quién escribir. */
@Component({
  selector: 'nx-platform-help',
  imports: [Modal, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    dl{display:grid;grid-template-columns:auto 1fr;gap:10px 14px;margin:0;align-items:center;font-size:14px}dd{margin:0}
    kbd{border:1px solid var(--color-line);border-radius:6px;padding:2px 7px;font:12px/1.5 var(--font-sans);white-space:nowrap}p{margin:16px 0 0;font-size:14px}
  `,
  template: `
    <nx-modal title="Ayuda" (closed)="ref.close()">
      <dl>
        <dt><kbd>Ctrl K</kbd></dt><dd>Buscar una empresa, un usuario, un correo o un ticket</dd>
        <dt><kbd>Ctrl ,</kbd></dt><dd>Abrir Configuración</dd>
        <dt><kbd>Esc</kbd></dt><dd>Cerrar menús y ventanas</dd>
      </dl>
      <p>Si algo no responde, revisa <a routerLink="/plataforma/estado" (click)="ref.close()">Estado del sistema</a>.
        @if (brand.value().supportEmail; as mail) { El correo de soporte que ven tus clientes es <a [href]="'mailto:' + mail">{{ mail }}</a>. }</p>
      <button footer type="button" class="btn btn-primary" (click)="ref.close()">Entendido</button>
    </nx-modal>
  `,
})
export class PlatformHelp {
  protected readonly ref = inject(DialogRef);
  protected readonly brand = inject(PlatformBrand);
}
