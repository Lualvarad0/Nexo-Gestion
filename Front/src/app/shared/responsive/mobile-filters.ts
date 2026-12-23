import { ConfigurableFocusTrap, ConfigurableFocusTrapFactory } from '@angular/cdk/a11y';
import { DestroyRef, Directive, ElementRef, NgZone, afterNextRender, effect, inject, input } from '@angular/core';
import { injectMobileList } from './media';

/** Marca el campo de búsqueda de una lista: en móvil queda arriba, fijo al hacer scroll, fuera del panel de filtros. */
@Directive({ selector: '[nxListSearch]' })
export class ListSearch {}

/** Marca filtros que están fuera del contenedor principal: en móvil pasan al mismo panel inferior. */
@Directive({ selector: '[nxFiltersExtra]' })
export class FiltersExtra {}

/**
 * Filtros de una lista. Por encima de 768 px el contenedor se muestra igual que siempre. En 768 px o menos:
 * - la búsqueda (`[nxListSearch]`) queda en una barra fija arriba, junto al botón «Filtros (N)»;
 * - los demás filtros y el orden pasan a un panel inferior que se abre con ese botón.
 * N cuenta los filtros con un valor distinto del inicial (selects, chips, casillas y campos); `[nxMobileFilters]="n"` lo fija.
 */
@Directive({ selector: '[nxMobileFilters]' })
export class MobileFilters {
  /** Cantidad de filtros activos. Si no se indica, se calcula a partir de los controles del panel. */
  readonly active = input<number | null | undefined | ''>(undefined, { alias: 'nxMobileFilters' });
  /** Título del panel. */
  readonly sheetTitle = input('Filtros y orden', { alias: 'nxMobileFiltersTitle' });

  private readonly host: HTMLElement = inject(ElementRef).nativeElement;
  private readonly mobile = injectMobileList();
  private readonly zone = inject(NgZone);
  private readonly trapFactory = inject(ConfigurableFocusTrapFactory);
  private bar?: HTMLDivElement;
  private button?: HTMLButtonElement;
  private head?: HTMLDivElement;
  private backdrop?: HTMLDivElement;
  private trap?: ConfigurableFocusTrap;
  private moved: { node: HTMLElement; marker: Comment }[] = [];
  private applied = false;
  private open = false;
  private observer?: MutationObserver;
  private ready = false;

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      this.ready = true;
      this.zone.runOutsideAngular(() => {
        this.observer = new MutationObserver(() => this.updateCount());
        this.host.addEventListener('input', this.updateCount);
        this.host.addEventListener('change', this.updateCount);
        this.host.addEventListener('click', this.deferCount);
        this.host.addEventListener('keydown', this.onKeydown);
      });
      this.sync();
    });
    effect(() => {
      this.mobile();
      this.active();
      if (this.ready) this.sync();
    });
    destroy.onDestroy(() => {
      this.restore();
      this.observer?.disconnect();
      this.host.removeEventListener('input', this.updateCount);
      this.host.removeEventListener('change', this.updateCount);
      this.host.removeEventListener('click', this.deferCount);
      this.host.removeEventListener('keydown', this.onKeydown);
    });
  }

  private sync(): void {
    if (this.mobile() && !this.applied) this.apply();
    else if (!this.mobile() && this.applied) this.restore();
    this.updateCount();
  }

  private apply(): void {
    this.applied = true;
    const host = this.host;
    const bar = document.createElement('div');
    bar.className = 'mf-bar';
    const header = document.querySelector<HTMLElement>('header.top, .top');
    if (header && getComputedStyle(header).position === 'sticky') bar.style.setProperty('--mf-top', header.offsetHeight + 'px');
    else bar.style.setProperty('--mf-top', '0px');
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'mf-button';
    button.setAttribute('aria-haspopup', 'dialog');
    button.setAttribute('aria-expanded', 'false');
    button.addEventListener('click', () => this.toggle(true));
    this.bar = bar;
    this.button = button;

    // La búsqueda sube a la barra fija; los filtros externos bajan al panel.
    const search = host.querySelector<HTMLElement>('[nxListSearch]') ?? document.querySelector<HTMLElement>(`[nxListSearch][data-mf-for="${host.id}"]`);
    host.parentNode!.insertBefore(bar, host);
    if (search) this.move(search, bar);
    bar.append(button);
    const scope = host.closest('main, .content, body') ?? document.body;
    for (const extra of scope.querySelectorAll<HTMLElement>('[nxFiltersExtra]')) {
      if (!host.contains(extra)) this.move(extra, host);
    }

    const head = document.createElement('div');
    head.className = 'mf-head';
    const title = document.createElement('h2');
    title.id = `mf-title-${Math.random().toString(36).slice(2, 8)}`;
    title.textContent = this.sheetTitle();
    const done = document.createElement('button');
    done.type = 'button';
    done.className = 'btn btn-primary mf-done';
    done.textContent = 'Ver resultados';
    done.addEventListener('click', () => this.toggle(false));
    head.append(title, done);
    host.prepend(head);
    this.head = head;
    host.classList.add('mf-sheet');
    host.setAttribute('role', 'dialog');
    host.setAttribute('aria-modal', 'true');
    host.setAttribute('aria-labelledby', title.id);
    host.setAttribute('data-mf-wrapped', '');

    const backdrop = document.createElement('div');
    backdrop.className = 'mf-backdrop';
    backdrop.addEventListener('click', () => this.toggle(false));
    host.parentNode!.insertBefore(backdrop, host);
    this.backdrop = backdrop;
    this.observer?.observe(host, { subtree: true, childList: true, attributes: true, attributeFilter: ['class', 'aria-pressed', 'aria-checked'] });
    this.setOpen(false);
  }

  private move(node: HTMLElement, target: HTMLElement): void {
    const marker = document.createComment('nx-mobile-filters');
    node.parentNode!.insertBefore(marker, node);
    target.append(node);
    this.moved.push({ node, marker });
  }

  private restore(): void {
    if (!this.applied) return;
    this.applied = false;
    this.observer?.disconnect();
    this.setOpen(false);
    for (const { node, marker } of this.moved.reverse()) {
      if (marker.parentNode) marker.parentNode.insertBefore(node, marker);
      marker.remove();
    }
    this.moved = [];
    this.bar?.remove();
    this.head?.remove();
    this.backdrop?.remove();
    this.trap?.destroy();
    this.trap = undefined;
    const host = this.host;
    host.classList.remove('mf-sheet', 'mf-open');
    for (const a of ['role', 'aria-modal', 'aria-labelledby', 'data-mf-wrapped', 'hidden', 'inert']) host.removeAttribute(a);
  }

  private toggle(open: boolean): void {
    this.setOpen(open);
    if (open) {
      this.trap ??= this.trapFactory.create(this.host);
      this.trap.focusInitialElementWhenReady();
    } else {
      this.button?.focus({ preventScroll: true });
    }
  }

  private setOpen(open: boolean): void {
    this.open = open;
    this.host.classList.toggle('mf-open', open);
    if (this.applied) {
      if (open) this.host.removeAttribute('inert');
      else this.host.setAttribute('inert', '');
    }
    this.backdrop?.classList.toggle('mf-open', open);
    this.button?.setAttribute('aria-expanded', String(open));
    document.documentElement.classList.toggle('mf-lock', open);
  }

  private readonly onKeydown = (event: KeyboardEvent) => {
    if (event.key === 'Escape' && this.open) {
      event.stopPropagation();
      this.toggle(false);
    }
  };

  private readonly deferCount = () => setTimeout(this.updateCount);

  /** Cuenta los filtros con un valor distinto del inicial y actualiza «Filtros (N)». */
  private readonly updateCount = () => {
    if (!this.button) return;
    const fixed = this.active();
    const n = typeof fixed === 'number' ? fixed : this.countActive();
    this.button.textContent = n ? `Filtros (${n})` : 'Filtros';
    this.button.setAttribute('aria-label', n ? `Filtros y orden, ${n} activos` : 'Filtros y orden');
    this.button.classList.toggle('on', n > 0);
  };

  private countActive(): number {
    let n = 0;
    const host = this.host;
    for (const select of host.querySelectorAll<HTMLSelectElement>('select')) {
      if (select.closest('[data-mf-ignore]')) continue;
      if (select.selectedIndex > 0) n++;
    }
    for (const input of host.querySelectorAll<HTMLInputElement>('input')) {
      if (input.closest('[data-mf-ignore], [nxListSearch]')) continue;
      if (input.type === 'checkbox' || input.type === 'radio') {
        if (input.checked !== input.defaultChecked) n++;
      } else if (input.value.trim()) n++;
    }
    for (const group of host.querySelectorAll<HTMLElement>('.chips, [role="group"]')) {
      if (group.closest('[data-mf-ignore]') || group.querySelector('.chips, [role="group"]')) continue;
      const chips = [...group.querySelectorAll<HTMLElement>('.chip, button[aria-pressed]')];
      if (!chips.length) continue;
      const on = chips.filter((c) => c.classList.contains('on') || c.getAttribute('aria-pressed') === 'true');
      // Un grupo exclusivo cuenta si la opción elegida no es la primera («Todos»); los conmutadores cuentan uno por uno.
      const exclusive = /^(todos|todas|todo)\b/i.test(chips[0].textContent?.trim() ?? '');
      n += exclusive ? (on.length && on[0] !== chips[0] ? 1 : 0) : on.length;
    }
    return n;
  }
}
