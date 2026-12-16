import { BreakpointObserver } from '@angular/cdk/layout';
import { Signal, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';

/**
 * Corte de la regla de tablas en móvil (docs/arquitectura.md): en 768 px o menos ninguna tabla se desliza en horizontal y
 * cada fila se muestra como tarjeta.
 */
export const MOBILE_LIST_QUERY = '(max-width: 768px)';

/** Señal que indica si la ventana está en el corte móvil de las listas. Debe llamarse en un contexto de inyección. */
export function injectMobileList(): Signal<boolean> {
  const breakpoints = inject(BreakpointObserver);
  return toSignal(breakpoints.observe(MOBILE_LIST_QUERY).pipe(map((state) => state.matches)), {
    initialValue: typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia(MOBILE_LIST_QUERY).matches,
  });
}
