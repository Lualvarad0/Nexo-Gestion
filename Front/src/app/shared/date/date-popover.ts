import { Overlay, type OverlayRef } from '@angular/cdk/overlay';
import { ComponentPortal } from '@angular/cdk/portal';
import { Injectable, inject } from '@angular/core';
import type { Iso } from './date-math';
import { DatePanel } from './date-panel';
import type { DateLimits, DateShortcut } from './date-rules';

export interface DatePopoverOptions {
  /** Elemento junto al que se abre; recibe el foco al cerrar. */
  origin: HTMLElement;
  limits: DateLimits;
  today: Iso;
  value: { from: Iso; to: Iso } | null;
  range?: boolean;
  clearable?: boolean;
  shortcuts?: DateShortcut[];
  startInYears?: boolean;
  /** `null` si se tocó «Borrar». */
  done: (value: { from: Iso; to: Iso } | null) => void;
  closed?: () => void;
}

/** Abre el calendario junto al campo o, hasta 900 px, como hoja desde abajo. Solo hay uno abierto a la vez. */
@Injectable({ providedIn: 'root' })
export class DatePopover {
  private readonly overlay = inject(Overlay);
  private current: (() => void) | null = null;

  /** Devuelve la función que lo cierra. */
  open(options: DatePopoverOptions): () => void {
    this.current?.();
    const sheet = window.matchMedia('(max-width: 900px)').matches;
    const position = this.overlay.position();
    const ref: OverlayRef = this.overlay.create(sheet ? {
      hasBackdrop: true, backdropClass: 'cdk-overlay-dark-backdrop', width: '100%', maxWidth: '100%',
      positionStrategy: position.global().bottom('0').centerHorizontally(), scrollStrategy: this.overlay.scrollStrategies.block(),
    } : {
      positionStrategy: position.flexibleConnectedTo(options.origin).withFlexibleDimensions(false).withPush(true).withViewportMargin(8).withPositions([
        { originX: 'start', originY: 'bottom', overlayX: 'start', overlayY: 'top', offsetY: 6 }, { originX: 'end', originY: 'bottom', overlayX: 'end', overlayY: 'top', offsetY: 6 },
        { originX: 'start', originY: 'top', overlayX: 'start', overlayY: 'bottom', offsetY: -6 }, { originX: 'end', originY: 'top', overlayX: 'end', overlayY: 'bottom', offsetY: -6 },
      ]),
      scrollStrategy: this.overlay.scrollStrategies.reposition(),
    });
    const panel = ref.attach(new ComponentPortal(DatePanel));
    const inputs = {
      limits: options.limits, today: options.today, value: options.value, range: !!options.range, sheet, clearable: !!options.clearable,
      shortcuts: options.shortcuts ?? [], startInYears: !!options.startInYears,
    };
    for (const [name, value] of Object.entries(inputs)) panel.setInput(name, value);

    let open = true;
    const close = (focus = true) => {
      if (!open) return;
      open = false;
      if (this.current === quiet) this.current = null;
      ref.dispose();
      if (focus) options.origin.focus({ preventScroll: true });
      options.closed?.();
    };
    const quiet = () => close(false);
    this.current = quiet;
    panel.instance.applied.subscribe((value) => { close(); options.done(value); });
    panel.instance.cleared.subscribe(() => { close(); options.done(null); });
    panel.instance.closed.subscribe(() => close());
    ref.backdropClick().subscribe(() => close());
    // En el propio panel, no en el documento: el overlay queda dentro de la ventana que lo abrió y Esc la cerraría también.
    ref.overlayElement.addEventListener('keydown', (event) => {
      if (event.key !== 'Escape') return;
      event.preventDefault();
      event.stopPropagation();
      close();
    });
    ref.outsidePointerEvents().subscribe((event) => { if (!options.origin.parentElement?.contains(event.target as Node)) quiet(); });
    // Cambiar entre escritorio y móvil con el calendario abierto lo dejaría en el lugar equivocado.
    const media = window.matchMedia('(max-width: 900px)');
    media.addEventListener('change', quiet, { once: true });
    ref.detachments().subscribe(() => { media.removeEventListener('change', quiet); quiet(); });
    panel.instance.focusStart();
    return quiet;
  }
}
