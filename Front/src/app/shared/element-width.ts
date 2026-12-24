import { DestroyRef, ElementRef, Signal, inject, signal } from '@angular/core';

/** Ancho del contenido del componente, en píxeles enteros. Cambia con el contenedor, no solo con la ventana. */
export function injectElementWidth(): Signal<number> {
  const width = signal(0);
  if (typeof ResizeObserver === 'undefined') return width;
  const observer = new ResizeObserver(([entry]) => width.set(Math.floor(entry.contentRect.width)));
  observer.observe(inject<ElementRef<HTMLElement>>(ElementRef).nativeElement);
  inject(DestroyRef).onDestroy(() => observer.disconnect());
  return width;
}
