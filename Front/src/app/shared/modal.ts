import { A11yModule } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from './icons';

/** Diálogo modal accesible: atrapa el foco, se cierra con Escape y devuelve el foco al cerrar. */
@Component({
  selector: 'nx-modal',
  imports: [A11yModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'fixed inset-0 z-[1000] grid place-items-center bg-[rgb(16_24_40/45%)] p-4 max-sm:items-end max-sm:p-2',
    '(keydown.escape)': 'closed.emit()',
  },
  template: `
    <div class="dialog" [class.max-w-[880px]]="wide()" [style.width]="wide() ? 'min(880px, calc(100vw - 16px))' : null"
      role="dialog" aria-modal="true" [attr.aria-labelledby]="id" cdkTrapFocus [cdkTrapFocusAutoCapture]="true">
      <div class="dialog-hd flex items-start gap-3">
        <div class="min-w-0 flex-1">
          <h2 [id]="id">{{ title() }}</h2>
          @if (subtitle()) {
            <p>{{ subtitle() }}</p>
          }
        </div>
        <button type="button" class="icon-btn size-8! border-0!" (click)="closed.emit()" aria-label="Cerrar">
          <svg [lucideIcon]="icons.close" aria-hidden="true"></svg>
        </button>
      </div>
      <div class="dialog-bd"><ng-content /></div>
      <div class="dialog-ft"><ng-content select="[footer]" /></div>
    </div>
  `,
})
export class Modal {
  private static next = 0;
  protected readonly id = `modal-title-${Modal.next++}`;
  protected readonly icons = ICONS;
  readonly title = input.required<string>();
  readonly subtitle = input<string>();
  readonly wide = input(false);
  readonly closed = output<void>();
}
