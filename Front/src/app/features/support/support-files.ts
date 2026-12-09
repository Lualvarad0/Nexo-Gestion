import { signal } from '@angular/core';

const TYPES = new Set(['image/png', 'image/jpeg', 'image/gif', 'image/webp', 'application/pdf']);
const SIZE_LIMIT = 5 * 1024 * 1024;

export class SupportFiles {
  readonly entries = signal<{ file: File; preview: string | null }[]>([]);
  readonly error = signal('');

  add(list: FileList | readonly File[] | null): void {
    if (!list?.length) return;
    this.error.set('');
    const next = [...this.entries()];
    for (const file of Array.from(list)) {
      if (next.length >= 5) { this.error.set('Puedes adjuntar hasta cinco archivos.'); break; }
      if (!TYPES.has(file.type) || file.size === 0 || file.size > SIZE_LIMIT) {
        this.error.set('Selecciona imágenes PNG, JPG, GIF, WebP o PDF de hasta 5 MB.');
        continue;
      }
      next.push({ file, preview: file.type.startsWith('image/') ? URL.createObjectURL(file) : null });
    }
    this.entries.set(next);
  }

  remove(index: number): void {
    const preview = this.entries()[index]?.preview;
    if (preview) URL.revokeObjectURL(preview);
    this.entries.update((entries) => entries.filter((_, position) => position !== index));
  }

  append(form: FormData): void {
    for (const { file } of this.entries()) form.append('archivos', file);
  }

  clear(): void {
    for (const { preview } of this.entries()) if (preview) URL.revokeObjectURL(preview);
    this.entries.set([]);
    this.error.set('');
  }
}

