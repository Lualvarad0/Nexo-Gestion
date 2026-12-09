import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import type { PrintProfile } from '../../interfaces/settings';

export const pickupReminderPresets = {
  friendly: {
    subject: 'Tu equipo está listo para retirar',
    body: 'Hola, {cliente}.\n\nTu equipo {equipo}, de la orden {orden}, ya está listo para retirar en {empresa}.\n\nSi necesitas coordinar la entrega, escríbenos. ¡Te esperamos!',
  },
  brief: {
    subject: 'Equipo listo para retirar',
    body: 'Hola, {cliente}. Tu equipo {equipo} (orden {orden}) ya está listo en {empresa}. ¡Te esperamos!',
  },
};

export function renderPickupReminder(text: string, values: Record<'cliente' | 'equipo' | 'orden' | 'empresa', string>): string {
  return text.replace(/\{(cliente|equipo|orden|empresa)\}/g, (_, key: keyof typeof values) => values[key]);
}

@Component({
  selector: 'nx-pickup-reminder-preview',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <article class="overflow-hidden rounded-2xl border border-line bg-white text-[#17202a]">
      <header class="flex items-center gap-3 bg-[#14204a] px-4 py-4 text-white">
        @if (profile().logoDataUrl; as logo) {
          <img class="size-12 shrink-0 rounded-lg bg-white object-contain p-1" [src]="logo" alt="" />
        } @else {
          <span class="grid size-12 shrink-0 place-items-center rounded-lg border border-white/40 font-bold" aria-hidden="true">{{ profile().logoInitials }}</span>
        }
        <div class="min-w-0 break-words"><strong>{{ profile().name }}</strong><div class="text-xs text-white/80">Servicio técnico</div></div>
      </header>
      <div class="px-4 py-5 sm:px-6">
        <h3 class="m-0 break-words text-lg font-bold">{{ subject() }}</h3>
        <p class="mb-0 whitespace-pre-wrap break-words text-sm leading-relaxed">{{ body() }}</p>
      </div>
      @if (profile().phone || profile().address || profile().city) {
        <footer class="border-t border-[#e6e9ef] bg-[#f4f6fa] px-4 py-3 text-sm sm:px-6">
          @if (profile().address || profile().city) {
            <div>{{ profile().address }}{{ profile().address && profile().city ? ' · ' : '' }}{{ profile().city }}</div>
          }
          @if (profile().phone; as phone) { <div>{{ phone }}</div> }
        </footer>
      }
    </article>
  `,
})
export class PickupReminderPreview {
  readonly profile = input.required<PrintProfile>();
  readonly subject = input.required<string>();
  readonly body = input.required<string>();
}
