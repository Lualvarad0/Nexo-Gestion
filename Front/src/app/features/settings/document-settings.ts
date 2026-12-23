import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { Api, type ApiError } from '../../api/core';
import { RECEIPT_FORMATS, type ReceiptFormat } from '../../api/service/intake-api';
import { ICONS } from '../../shared/icons';
import { Toaster } from '../../shared/toaster';

/** Tamaño del recibo y accesos a la numeración y los textos, que ya tienen su propia pantalla. */
@Component({
  selector: 'nx-document-settings',
  imports: [LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card">
      <div class="card-hd"><svg [lucideIcon]="icons.file" class="size-5" aria-hidden="true"></svg><h3>Recibo de servicio técnico</h3></div>
      <div class="card-bd flex flex-col gap-4">
        @if (saved.hasValue()) {
          <div class="field max-w-[320px]">
            <label for="receipt-format">Tamaño del recibo</label>
            <select id="receipt-format" class="input" #size (change)="format.set($any(size.value))">
              @for (option of formats; track option.value) { <option [value]="option.value" [selected]="option.value === current()">{{ option.label }}</option> }
            </select>
            <small class="muted">Sale elegido al recibir un equipo. Ahí puedes cambiarlo para un caso puntual.</small>
          </div>
          <div class="flex flex-wrap gap-2">
            <button class="btn btn-primary" type="button" [disabled]="busy()" (click)="save()">{{ busy() ? 'Guardando…' : 'Guardar' }}</button>
            <a class="btn btn-secondary" routerLink="/app/configuracion/servicio-tecnico">Numeración de órdenes</a>
            <a class="btn btn-secondary" routerLink="/app/configuracion/servicio-tecnico/comprobante">Textos del comprobante</a>
          </div>
        } @else if (saved.error()) {
          <p role="alert">No pudimos cargar los ajustes. <button class="btn btn-secondary" type="button" (click)="saved.reload()">Reintentar</button></p>
        } @else { <p class="muted" role="status">Cargando…</p> }
      </div>
    </section>
  `,
})
export class DocumentSettings {
  private readonly api = inject(Api);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly formats = RECEIPT_FORMATS;
  protected readonly format = signal<ReceiptFormat | null>(null);
  protected readonly busy = signal(false);
  protected readonly saved = rxResource({ stream: () => this.api.get<{ receiptFormat: ReceiptFormat }>('/settings/documents') });

  protected current(): ReceiptFormat {
    return this.format() ?? (this.saved.hasValue() ? this.saved.value().receiptFormat : 'a5');
  }

  protected async save(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      this.saved.set(await firstValueFrom(this.api.put<{ receiptFormat: ReceiptFormat }>('/settings/documents', { receiptFormat: this.current() })));
      this.toaster.show('Documentos revisados y guardados.');
    } catch (error) {
      this.toaster.show((error as ApiError).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
