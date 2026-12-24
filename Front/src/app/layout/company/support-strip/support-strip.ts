import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, effect, inject, output, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { LucideClockPlus, LucideDynamicIcon, LucideShieldUser } from '@lucide/angular';
import { map, timer } from 'rxjs';
import { AuthApi } from '../../../api/auth';
import { AuthStore } from '../../../core/auth/auth-store';
import { SupportSession } from '../../../core/auth/support-session';
import type { SupportActivity } from '../../../interfaces/auth';
import { ICONS } from '../../../shared/icons';
import { Modal } from '../../../shared/modal';
import { Toaster } from '../../../shared/toaster';
import { markReadOnlyButtons } from './read-only-buttons';

/** Franja del modo soporte. Está mientras dure el acceso y no se puede ocultar. */
@Component({
  selector: 'nx-support-strip',
  imports: [LucideDynamicIcon, Modal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './support-strip.html',
  styleUrl: './support-strip.css',
})
export class SupportStrip {
  protected readonly auth = inject(AuthStore);
  protected readonly session = inject(SupportSession);
  private readonly api = inject(AuthApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = { ...ICONS, shield: LucideShieldUser.icon, more: LucideClockPlus.icon };
  /** Alto real de la franja: en el teléfono el texto ocupa varias líneas. */
  readonly height = output<number>();

  private readonly now = toSignal(timer(0, 1000).pipe(map(() => Date.now())), { initialValue: Date.now() });
  protected readonly left = computed(() => Math.max(0, Math.ceil((this.auth.supportEndsAt() - this.now()) / 1000)));
  protected readonly clock = computed(() => {
    const [h, m, s] = [Math.floor(this.left() / 3600), Math.floor(this.left() / 60) % 60, this.left() % 60].map((n) => String(n).padStart(2, '0'));
    return h === '00' ? `${m}:${s}` : `${h}:${m}:${s}`;
  });
  protected readonly low = computed(() => this.left() < 300);

  protected readonly activity = signal<SupportActivity | null>(null);
  protected readonly duration = computed(() => {
    const support = this.auth.support();
    if (!support) return '';
    const total = Math.max(0, Math.round((Date.parse(support.expiresAt) - Date.parse(support.startedAt)) / 1000) - this.left());
    const [h, m, s] = [Math.floor(total / 3600), Math.floor(total / 60) % 60, total % 60];
    return `${h ? h + ' h ' : ''}${m} min ${s} s`;
  });

  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const observer = new ResizeObserver(() => this.height.emit(host.offsetHeight));
      observer.observe(host);
      const undo = markReadOnlyButtons(host.ownerDocument, () => this.toaster.show('Modo solo lectura: no se pueden hacer cambios en soporte', 'info'));
      destroy.onDestroy(() => { observer.disconnect(); undo(); });
    });
    // Al llegar a cero manda el servidor: puede que otra pestaña lo haya ampliado.
    effect(() => {
      this.now();
      if (this.left() === 0 && this.auth.support()) untracked(() => void this.session.check());
    });
    effect(() => {
      if (this.session.leaving()) untracked(() => void this.summarize());
    });
  }

  private async summarize(): Promise<void> {
    this.activity.set(null);
    try { this.activity.set((await this.api.supportStatus()).open); } catch { /* La confirmación funciona sin el conteo. */ }
  }
}
