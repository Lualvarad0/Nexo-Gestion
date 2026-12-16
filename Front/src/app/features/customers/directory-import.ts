import { ResponsiveTable } from '../../shared/responsive';
﻿import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { DirectoryApi, type DirectoryImportResult } from '../../api/customers/directory-api';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { apiMessage, saveWorkbook } from './directory-lookups';

@Component({
  selector: 'nx-directory-import',
  imports: [ResponsiveTable, Modal, LucideDynamicIcon],
  templateUrl: './directory-import.html',
  styleUrl: './directory-import.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DirectoryImportDialog {
  private readonly api = inject(DirectoryApi);
  readonly closed = output<void>();
  readonly imported = output<void>();
  protected readonly icons = ICONS;
  protected readonly step = signal<1 | 2 | 3>(1);
  protected readonly file = signal<File | null>(null);
  protected readonly result = signal<DirectoryImportResult | null>(null);
  protected readonly working = signal(false);
  protected readonly error = signal('');

  protected choose(event: Event): void {
    const field = event.target as HTMLInputElement;
    const file = field.files?.[0] ?? null;
    this.error.set('');
    if (file && (!/\.(xlsx|csv)$/i.test(file.name) || file.size > 2_000_000 || !file.size)) {
      this.error.set('Selecciona un archivo .xlsx o .csv de hasta 2 MB.');
      this.file.set(null);
      field.value = '';
      return;
    }
    this.file.set(file);
  }

  protected async template(): Promise<void> {
    this.error.set('');
    try { saveWorkbook(await firstValueFrom(this.api.template()), 'plantilla-clientes.xlsx'); }
    catch (error) { this.error.set(apiMessage(error, 'No se pudo descargar la plantilla.')); }
  }

  protected async run(confirm: boolean): Promise<void> {
    const file = this.file();
    if (!file || this.working()) return;
    this.working.set(true);
    this.error.set('');
    try {
      this.result.set(await firstValueFrom(this.api.importFile(file, confirm)));
      this.step.set(confirm ? 3 : 2);
      if (confirm) this.imported.emit();
    } catch (error) {
      this.error.set(apiMessage(error, 'No se pudo procesar el archivo.'));
    } finally { this.working.set(false); }
  }
}

