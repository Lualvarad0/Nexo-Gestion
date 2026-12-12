import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { LucideDynamicIcon, type LucideIconData } from '@lucide/angular';
import { ICONS } from './icons';
import { Toaster, type Toast } from './toaster';

@Component({
  selector: 'nx-toasts',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'pointer-events-none fixed top-[76px] right-5 z-[1100] flex flex-col gap-2 max-sm:left-3 max-sm:right-3', role: 'status', 'aria-live': 'polite' },
  template: `
    @for (t of toaster.items(); track t.id) {
      <div class="pointer-events-auto flex max-w-[380px] items-center gap-2.5 rounded-[10px] bg-ink px-4 py-3 text-white shadow-pop">
        <svg [lucideIcon]="iconFor(t.tone)" class="size-[18px] flex-none" [class]="colorFor(t.tone)" aria-hidden="true"></svg>
        <span class="flex-1">{{ t.text }}</span>
        <button class="grid size-6 place-items-center rounded text-white/70 hover:text-white" (click)="toaster.dismiss(t.id)" aria-label="Cerrar aviso">
          <svg [lucideIcon]="icons.close" class="size-4" aria-hidden="true"></svg>
        </button>
      </div>
    }
  `,
})
export class Toasts {
  protected readonly icons = ICONS;
  protected readonly toaster = inject(Toaster);

  protected iconFor(tone: Toast['tone']): LucideIconData {
    return tone === 'ok' ? ICONS.ok : tone === 'err' ? ICONS.error : ICONS.info;
  }

  protected colorFor(tone: Toast['tone']): string {
    return tone === 'ok' ? 'text-green-400' : tone === 'err' ? 'text-red-400' : 'text-sky-300';
  }
}
