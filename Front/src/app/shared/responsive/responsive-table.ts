import { DestroyRef, Directive, ElementRef, NgZone, afterNextRender, effect, inject, input, isDevMode } from '@angular/core';
import { ICONS } from '../icons';
import { BottomSheet } from './bottom-sheet';
import { injectMobileList } from './media';

/**
 * Papel de cada columna en la tarjeta móvil. Se declara en el `<th>` con `data-rt` (o en un `<td>` para cambiarlo en una fila):
 * - `titulo`: fila 1, a la izquierda (con `data-rt-icon` se antepone un ícono).
 * - `estado`: fila 1, etiqueta a la derecha.
 * - `secundario`: fila 2, en gris.
 * - `dato`: fila 3, «ícono + valor» (`data-rt-icon` en el `<th>`; sin ícono se muestra el encabezado). Máximo 3 por fila.
 * - `importe`: valor destacado a la derecha de la fila 1 (subtotales, totales de una línea).
 * - `accion`: pie con una acción principal (la marcada con `data-rt-primary` o la primera) y «⋯» con las demás.
 * - `seleccion`: casilla de selección múltiple; en móvil se activa manteniendo presionada la tarjeta.
 * - `bloque`: contenido que ocupa todo el ancho (campos de edición, notas).
 * - `oculta`: no se muestra en móvil.
 */
export type ColumnRole = 'titulo' | 'estado' | 'secundario' | 'dato' | 'importe' | 'accion' | 'seleccion' | 'bloque' | 'oculta';

const ROLES = new Set<ColumnRole>(['titulo', 'estado', 'secundario', 'dato', 'importe', 'accion', 'seleccion', 'bloque', 'oculta']);
const MAX_DATA = 3;
const INTERACTIVE = 'a[href], button, input, select, textarea, label, summary, [role="button"], [role="checkbox"], [role="switch"], [contenteditable="true"]';
const LONG_PRESS_MS = 500;

/**
 * Tabla adaptable: por encima de 768 px no cambia nada; en 768 px o menos cada fila se muestra como tarjeta según el papel de sus
 * columnas, sin desplazamiento horizontal. Uso: `<table class="data" nxResponsiveTable="Facturas">` y `<th data-rt="titulo">`.
 */
@Directive({ selector: 'table[nxResponsiveTable]' })
export class ResponsiveTable {
  /** Nombre de la lista para lectores de pantalla en móvil (si la tabla no tiene `aria-label` ni `aria-labelledby`). */
  readonly listName = input('', { alias: 'nxResponsiveTable' });

  private readonly table: HTMLTableElement = inject(ElementRef).nativeElement;
  private readonly mobile = injectMobileList();
  private readonly sheet = inject(BottomSheet);
  private readonly zone = inject(NgZone);
  private observer?: MutationObserver;
  private frame = 0;
  private applied = false;
  private warned = false;
  private press?: { timer: number; x: number; y: number; row: HTMLTableRowElement };
  private suppressClick = false;

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      this.zone.runOutsideAngular(() => {
        this.observer = new MutationObserver(records => {
          // Cada tabla anidada administra sus propias tarjetas.
          if (records.some(r => (r.target as Element).closest?.('table') === this.table)) this.schedule();
        });
        this.table.addEventListener('click', this.onClickCapture, true);
        this.table.addEventListener('click', this.onCellClick);
        this.table.addEventListener('keydown', this.onKeydown);
        this.table.addEventListener('pointerdown', this.onPointerDown);
        this.table.addEventListener('pointermove', this.onPointerMove);
        this.table.addEventListener('pointerup', this.cancelPress);
        this.table.addEventListener('pointercancel', this.cancelPress);
        this.table.addEventListener('contextmenu', this.onContextMenu);
        this.table.addEventListener('change', this.onChange);
      });
      this.render();
    });
    effect(() => {
      this.mobile();
      this.listName();
      if (this.observer) this.render();
    });
    destroy.onDestroy(() => {
      this.observer?.disconnect();
      cancelAnimationFrame(this.frame);
      this.cancelPress();
      this.table.removeEventListener('click', this.onClickCapture, true);
      this.table.removeEventListener('click', this.onCellClick);
      this.table.removeEventListener('keydown', this.onKeydown);
      this.table.removeEventListener('pointerdown', this.onPointerDown);
      this.table.removeEventListener('pointermove', this.onPointerMove);
      this.table.removeEventListener('pointerup', this.cancelPress);
      this.table.removeEventListener('pointercancel', this.cancelPress);
      this.table.removeEventListener('contextmenu', this.onContextMenu);
      this.table.removeEventListener('change', this.onChange);
    });
  }

  private schedule(): void {
    cancelAnimationFrame(this.frame);
    this.frame = requestAnimationFrame(() => this.render());
  }

  /** Vuelve a construir las tarjetas: se llama al cambiar el corte o las filas. */
  private render(): void {
    this.observer?.disconnect();
    this.restore();
    if (this.mobile()) this.apply();
    this.observer?.observe(this.table, { childList: true, subtree: true });
  }

  private headerCells(): HTMLTableCellElement[] {
    const rows = this.table.tHead?.rows;
    return rows?.length ? [...rows[rows.length - 1].cells] : [];
  }

  private apply(): void {
    const table = this.table;
    this.applied = true;
    table.classList.add('rt-cards');
    table.setAttribute('role', 'list');
    if (!table.hasAttribute('aria-label') && !table.hasAttribute('aria-labelledby') && this.listName()) {
      table.setAttribute('aria-label', this.listName());
      table.setAttribute('data-rt-label', '');
    }
    for (const section of [table.tHead, ...table.tBodies, table.tFoot]) section?.setAttribute('role', 'presentation');
    table.tHead?.setAttribute('aria-hidden', 'true');

    const headers = this.headerCells();
    const roles: (ColumnRole | null)[] = [];
    const icons: (string | null)[] = [];
    const labels: string[] = [];
    for (const th of headers) {
      const role = (th.dataset['rt'] as ColumnRole | undefined) ?? null;
      for (let i = 0; i < Math.max(1, th.colSpan); i++) {
        roles.push(role && ROLES.has(role) ? role : null);
        icons.push(th.dataset['rtIcon'] ?? null);
        labels.push((th.dataset['rtLabel'] ?? th.textContent ?? '').trim());
      }
    }
    if (isDevMode() && !this.warned && headers.length && roles.some((r) => !r)) {
      this.warned = true;
      console.warn('nxResponsiveTable: cada <th> debe declarar data-rt; las columnas sin papel se muestran como dato.', table);
    }
    const selectable = roles.includes('seleccion');
    table.classList.toggle('rt-selectable', selectable);

    for (const body of table.tBodies) {
      for (const row of body.rows) this.applyRow(row, roles, icons, labels);
    }
    if (table.tFoot) for (const row of table.tFoot.rows) row.classList.add('rt-foot');
    this.syncSelecting();
  }

  private applyRow(row: HTMLTableRowElement, roles: (ColumnRole | null)[], icons: (string | null)[], labels: string[]): void {
    row.setAttribute('role', 'listitem');
    row.classList.add('rt-row');
    const cells = [...row.cells];
    if (cells.length === 1 && (cells[0].colSpan > 1 || roles.length > 1)) {
      row.classList.add('rt-full');
      cells[0].setAttribute('role', 'presentation');
      return;
    }
    let index = 0;
    let data = 0;
    let title: HTMLTableCellElement | null = null;
    let actions: HTMLTableCellElement | null = null;
    for (const cell of cells) {
      const explicit = cell.dataset['rt'] && !cell.hasAttribute('data-rt-auto') ? (cell.dataset['rt'] as ColumnRole) : null;
      let role: ColumnRole = explicit ?? roles[index] ?? 'dato';
      const icon = cell.dataset['rtIcon'] ?? icons[index];
      const label = labels[index] ?? '';
      index += Math.max(1, cell.colSpan);
      if (role === 'dato' && ++data > MAX_DATA) {
        role = 'oculta';
        this.prefix(cell, null, label, true);
        cell.classList.add('rt-extra');
      }
      if (!explicit) {
        cell.dataset['rt'] = role;
        cell.setAttribute('data-rt-auto', '');
      } else {
        cell.setAttribute('data-rt-effective', role);
      }
      cell.classList.add('rt-' + role);
      cell.setAttribute('role', 'presentation');
      if (role === 'dato' || role === 'importe') this.prefix(cell, icon, label, role === 'dato');
      if (role === 'titulo') {
        title = cell;
        if (icon) this.prefixIcon(cell, icon);
      }
      if (role === 'accion') actions = cell;
    }
    const extra = cells.filter(cell => cell.classList.contains('rt-extra'));
    if (extra.length) {
      const holder = document.createElement('td');
      holder.dataset['rtInjected'] = '';
      holder.className = 'rt-accion';
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'btn btn-secondary';
      button.textContent = 'Ver detalle';
      button.setAttribute('aria-expanded','false');
      button.addEventListener('click', event => {
        event.stopPropagation();
        const open = button.getAttribute('aria-expanded') !== 'true';
        button.firstChild!.nodeValue = open ? 'Ocultar detalle' : 'Ver detalle';
        button.setAttribute('aria-expanded', String(open));
        for (const item of extra) {
          item.classList.toggle('rt-oculta', !open);
          item.classList.toggle('rt-bloque', open);
        }
      });
      button.dataset['rtInjected'] = '';
      button.classList.add('rt-expand');
      (actions ?? holder).append(button);
      if (!actions) row.append(holder);
    }
    // Tarjeta tocable: la fila que ya abre algo al hacer clic, o el primer enlace del título.
    const opener = row.classList.contains('clickable') || row.hasAttribute('data-rt-open');
    const link = (title as HTMLTableCellElement | null)?.querySelector<HTMLElement>('a[href],button');
    if (opener) for (const cell of cells) this.guard(cell);
    const expand = row.querySelector<HTMLElement>('.rt-expand');
    if (!extra.length && !actions && (opener || link)) {
      const footer = document.createElement('td');
      footer.className = 'rt-accion';
      footer.dataset['rtInjected'] = '';
      const view = document.createElement('button');
      view.className = 'btn btn-secondary rt-view';
      view.type = 'button';
      view.textContent = 'Ver detalle';
      view.addEventListener('click', event => {
        event.stopPropagation();
        this.zone.run(() => (link ?? row).click());
      });
      footer.append(view);
      row.append(footer);
    }
    if (opener || link || expand) {
      row.classList.add('rt-tap');
      if (opener && !link) {
        if (!row.hasAttribute('tabindex')) {
          row.tabIndex = 0;
          row.setAttribute('data-rt-tabindex', '');
        }
      }
    }
    if (actions) {
      const heading = title as HTMLTableCellElement | null;
      this.applyActions(actions, (heading?.querySelector('b, strong, a')?.textContent ?? heading?.textContent ?? '').trim());
    }
  }

  private readonly guarded = new WeakSet<HTMLTableCellElement>();

  /** En una fila que abre el detalle, el clic en un botón o enlace de la celda no llega a la fila. */
  private guard(cell: HTMLTableCellElement): void {
    if (this.guarded.has(cell)) return;
    this.guarded.add(cell);
    cell.addEventListener('click', (event) => {
      if (this.applied && this.isInteractive(event.target, cell)) event.stopPropagation();
    });
  }

  /** Antepone el ícono (o la etiqueta visible) y el nombre de la columna para lectores de pantalla. */
  private prefix(cell: HTMLTableCellElement, icon: string | null, label: string, visibleLabel: boolean): void {
    const span = document.createElement('span');
    span.className = 'rt-k';
    span.setAttribute('data-rt-injected', '');
    const svg = icon ? this.icon(icon) : null;
    if (svg) span.append(svg);
    if (label) {
      const text = document.createElement('span');
      text.className = svg || !visibleLabel ? 'sr-only' : 'rt-k-text';
      text.textContent = label + (svg || !visibleLabel ? ': ' : '');
      span.append(text);
    }
    if (span.childNodes.length) cell.prepend(span);
  }

  private prefixIcon(cell: HTMLTableCellElement, icon: string): void {
    const svg = this.icon(icon);
    if (!svg) return;
    const tile = document.createElement('span');
    tile.className = 'rt-avatar';
    tile.setAttribute('data-rt-injected', '');
    tile.append(svg);
    cell.prepend(tile);
  }

  private icon(name: string): SVGSVGElement | null {
    const data = (ICONS as Record<string, { node: readonly (readonly [string, Record<string, string | number>])[] }>)[name];
    if (!data) return null;
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    for (const [k, v] of Object.entries({ viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', 'stroke-width': '2', 'stroke-linecap': 'round', 'stroke-linejoin': 'round', 'aria-hidden': 'true', class: 'rt-icon' }))
      svg.setAttribute(k, v);
    for (const [tag, attrs] of data.node) {
      const child = document.createElementNS(ns, tag);
      for (const [k, v] of Object.entries(attrs)) if (k !== 'key') child.setAttribute(k, String(v));
      svg.append(child);
    }
    return svg;
  }

  /** Deja visible una acción principal y agrupa las demás en «⋯», que abre el panel inferior. */
  private applyActions(cell: HTMLTableCellElement, title: string): void {
    const all = [...cell.querySelectorAll<HTMLElement>('a[href], button, [role="button"]')].filter(el => el.classList.contains('rt-expand') || !el.closest('[data-rt-injected]'));
    if (all.length <= 1) return;
    const primary = all.find((el) => el.hasAttribute('data-rt-primary')) ?? all[0];
    const rest = all.filter((el) => el !== primary);
    for (const el of rest) el.classList.add('rt-overflow');
    const more = document.createElement('button');
    more.type = 'button';
    more.className = 'rt-more';
    more.setAttribute('data-rt-injected', '');
    more.setAttribute('aria-haspopup', 'dialog');
    more.setAttribute('aria-label', title ? `Más acciones de ${title}` : 'Más acciones');
    more.textContent = '⋯';
    more.addEventListener('click', (event) => {
      event.stopPropagation();
      const actions = rest.map((el) => ({
        label: (el.getAttribute('aria-label') || el.textContent || el.getAttribute('title') || 'Acción').trim(),
        disabled: el.hasAttribute('disabled') || el.getAttribute('aria-disabled') === 'true',
        danger: /eliminar|quitar|anular|borrar|retirar|cancelar/i.test(el.getAttribute('aria-label') || el.textContent || ''),
        run: () => this.zone.run(() => el.click()),
      }));
      this.zone.run(() => this.sheet.open(title || 'Acciones', actions, more));
    });
    cell.append(more);
  }

  private restore(): void {
    if (!this.applied) return;
    this.applied = false;
    const table = this.table;
    table.classList.remove('rt-cards', 'rt-selectable', 'rt-selecting');
    table.removeAttribute('role');
    if (table.hasAttribute('data-rt-label')) {
      table.removeAttribute('aria-label');
      table.removeAttribute('data-rt-label');
    }
    for (const section of [table.tHead, ...table.tBodies, table.tFoot]) section?.removeAttribute('role');
    table.tHead?.removeAttribute('aria-hidden');
    for (const el of table.querySelectorAll('[data-rt-injected]')) if (el.closest('table') === table) el.remove();
    for (const el of table.querySelectorAll('.rt-overflow')) if (el.closest('table') === table) el.classList.remove('rt-overflow');
    for (const row of table.querySelectorAll<HTMLTableRowElement>('tr')) {
      if (row.closest('table') !== table) continue;
      row.classList.remove('rt-row', 'rt-full', 'rt-tap', 'rt-foot', 'rt-selected');
      row.removeAttribute('role');
      if (row.hasAttribute('data-rt-tabindex')) {
        row.removeAttribute('tabindex');
        row.removeAttribute('data-rt-tabindex');
      }
    }
    for (const cell of table.querySelectorAll<HTMLTableCellElement>('td, th')) {
      if (cell.closest('table') !== table) continue;
      for (const c of [...cell.classList]) if (c.startsWith('rt-')) cell.classList.remove(c);
      if (cell.closest('tbody')) cell.removeAttribute('role');
      cell.removeAttribute('data-rt-effective');
      if (cell.hasAttribute('data-rt-auto')) {
        cell.removeAttribute('data-rt-auto');
        delete cell.dataset['rt'];
      }
    }
  }

  private rowOf(target: EventTarget | null): HTMLTableRowElement | null {
    const row = (target as Element | null)?.closest?.('tr');
    return row && row.closest('table') === this.table && row.classList.contains('rt-row') && !row.classList.contains('rt-full') ? row : null;
  }

  private checkbox(row: HTMLTableRowElement): HTMLInputElement | null {
    return row.querySelector<HTMLInputElement>('.rt-seleccion input[type="checkbox"]');
  }

  private isInteractive(target: EventTarget | null, row: HTMLElement): boolean {
    const el = (target as Element | null)?.closest?.(INTERACTIVE);
    return !!el && row.contains(el) && el !== row;
  }

  private syncSelecting(): void {
    if (!this.table.classList.contains('rt-selectable')) return;
    let any = false;
    for (const row of this.table.querySelectorAll<HTMLTableRowElement>(':scope > tbody > tr.rt-row')) {
      const checked = !!this.checkbox(row)?.checked;
      row.classList.toggle('rt-selected', checked);
      any ||= checked;
    }
    this.table.classList.toggle('rt-selecting', any);
  }

  /** Captura: tras mantener presionado se ignora el clic; en modo selección tocar la tarjeta marca su casilla. */
  private readonly onClickCapture = (event: MouseEvent) => {
    if (!this.applied) return;
    if (this.suppressClick) {
      this.suppressClick = false;
      event.stopPropagation();
      event.preventDefault();
      return;
    }
    const row = this.rowOf(event.target);
    if (!row || !this.table.classList.contains('rt-selecting') || this.isInteractive(event.target, row)) return;
    event.stopPropagation();
    event.preventDefault();
    this.checkbox(row)?.click();
  };

  /** Los botones y enlaces de la tarjeta no abren el detalle; tocar el resto de la tarjeta sí. */
  private readonly onCellClick = (event: MouseEvent) => {
    if (!this.applied) return;
    const row = this.rowOf(event.target);
    if (!row || !row.classList.contains('rt-tap')) return;
    if (this.isInteractive(event.target, row)) return;
    if (row.classList.contains('clickable') || row.hasAttribute('data-rt-open')) return; // la fila ya tiene su propio manejador
    const link = row.querySelector<HTMLElement>('.rt-titulo a[href],.rt-titulo button');
    const target = link ?? row.querySelector<HTMLElement>('.rt-expand');
    if (target) this.zone.run(() => target.click());
  };

  private readonly onKeydown = (event: KeyboardEvent) => {
    if (!this.applied || (event.key !== 'Enter' && event.key !== ' ')) return;
    const row = event.target as HTMLElement;
    if (row.tagName !== 'TR' || !row.hasAttribute('data-rt-tabindex')) return;
    event.preventDefault();
    this.zone.run(() => row.click());
  };

  private readonly onPointerDown = (event: PointerEvent) => {
    if (!this.applied || !this.table.classList.contains('rt-selectable') || event.button !== 0) return;
    const row = this.rowOf(event.target);
    if (!row || this.isInteractive(event.target, row) || !this.checkbox(row)) return;
    this.cancelPress();
    this.press = {
      row,
      x: event.clientX,
      y: event.clientY,
      timer: window.setTimeout(() => {
        const box = this.checkbox(row);
        this.press = undefined;
        if (!box) return;
        this.suppressClick = true;
        this.zone.run(() => box.click());
        navigator.vibrate?.(15);
      }, LONG_PRESS_MS),
    };
  };

  private readonly onPointerMove = (event: PointerEvent) => {
    if (this.press && Math.hypot(event.clientX - this.press.x, event.clientY - this.press.y) > 10) this.cancelPress();
  };

  private readonly cancelPress = () => {
    if (this.press) clearTimeout(this.press.timer);
    this.press = undefined;
  };

  private readonly onContextMenu = (event: Event) => {
    if (this.applied && this.table.classList.contains('rt-selectable') && this.rowOf(event.target)) event.preventDefault();
  };

  private readonly onChange = (event: Event) => {
    if (this.applied && (event.target as Element).closest('.rt-seleccion')) this.syncSelecting();
  };
}
