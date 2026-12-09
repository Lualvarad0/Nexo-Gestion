import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { SupportFiles } from './support-files';

@Component({
  selector: 'nx-support-upload',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <label class="btn btn-secondary upload-picker">
      <svg [lucideIcon]="icons.clip" aria-hidden="true"></svg> Adjuntar
      <input type="file" class="sr-only" multiple accept="image/png,image/jpeg,image/gif,image/webp,application/pdf"
        aria-label="Adjuntar imágenes o PDF" (change)="picked($event)" />
    </label>
    @if (files().entries().length) {
      <ul class="upload-files">
        @for (entry of files().entries(); track entry.preview ?? entry.file; let index = $index) {
          <li>
            @if (entry.preview) { <img [src]="entry.preview" alt="" /> }
            <span class="truncate">{{ entry.file.name }}</span>
            <button class="icon-btn" type="button" [attr.aria-label]="'Quitar ' + entry.file.name"
              (click)="files().remove(index)"><svg [lucideIcon]="icons.close" aria-hidden="true"></svg></button>
          </li>
        }
      </ul>
    }
    @if (files().error(); as error) { <p role="alert" class="text-err small">{{ error }}</p> }
  `,
  styles: [`
    :host { display: block; min-width: 0; }
    .upload-picker { min-height: 44px; position: relative; }
    .upload-picker:focus-within { outline: 2px solid var(--color-brand); outline-offset: 2px; }
    .upload-files { display: flex; flex-wrap: wrap; gap: var(--spacing); list-style: none; margin: var(--spacing) 0 0; padding: 0; }
    .upload-files li { display: flex; align-items: center; gap: var(--spacing); max-width: 100%; border: 1px solid var(--color-line); border-radius: var(--radius-sm); padding: var(--spacing); font-size: var(--text-xs); }
    .upload-files img { width: 36px; height: 36px; object-fit: cover; border-radius: var(--radius-sm); }
    .upload-files button { flex: none; min-width: 44px; min-height: 44px; }
  `],
})
export class SupportUpload {
  readonly files = input.required<SupportFiles>();
  protected readonly icons = ICONS;
  protected picked(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.files().add(input.files);
    input.value = '';
  }
}

