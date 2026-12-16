import { BreakpointObserver } from '@angular/cdk/layout';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { BehaviorSubject, map } from 'rxjs';
import { BottomSheet } from './bottom-sheet';
import { ResponsiveTable } from './responsive-table';

@Component({
  imports: [ResponsiveTable],
  template: `
    <table class="data" nxResponsiveTable="Facturas">
      <thead><tr>
        <th data-rt="seleccion"></th><th data-rt="titulo" data-rt-icon="receipt">Factura</th><th data-rt="secundario">Cliente</th>
        <th data-rt="dato" data-rt-icon="calendar">Fecha</th><th data-rt="dato">Valor</th><th data-rt="dato">Saldo</th><th data-rt="dato">Extra</th>
        <th data-rt="estado">Estado</th><th data-rt="accion">Acciones</th>
      </tr></thead>
      <tbody>
        @for (r of rows(); track r) {
          <tr class="clickable" (click)="opened.set(r)">
            <td><input type="checkbox" [attr.aria-label]="'Seleccionar ' + r" /></td>
            <td>{{ r }}</td><td>Cliente</td><td>01/12</td><td>$10</td><td>$0</td><td>x</td><td>Pagado</td>
            <td><button class="pay" (click)="paid.set(r)">Cobrar</button><button class="del" (click)="deleted.set(r)">Anular</button></td>
          </tr>
        } @empty {
          <tr><td colspan="9">Sin facturas</td></tr>
        }
      </tbody>
    </table>
  `,
})
class Host {
  readonly rows = signal(['F-1', 'F-2']);
  readonly opened = signal('');
  readonly paid = signal('');
  readonly deleted = signal('');
}

describe('ResponsiveTable', () => {
  let mobile: BehaviorSubject<boolean>;
  let sheet: { open: ReturnType<typeof vi.fn> };

  const setup = async (isMobile: boolean) => {
    mobile = new BehaviorSubject(isMobile);
    sheet = { open: vi.fn() };
    TestBed.configureTestingModule({
      providers: [
        { provide: BreakpointObserver, useValue: { observe: () => mobile.pipe(map((matches) => ({ matches, breakpoints: {} }))) } },
        { provide: BottomSheet, useValue: sheet },
      ],
    });
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();
    await new Promise((r) => requestAnimationFrame(r));
    return { fixture, table: fixture.nativeElement.querySelector('table') as HTMLTableElement };
  };

  it('leaves the desktop table untouched', async () => {
    const { table } = await setup(false);
    expect(table.classList.contains('rt-cards')).toBe(false);
    expect(table.getAttribute('role')).toBeNull();
    expect(table.querySelector('[data-rt-injected]')).toBeNull();
  });

  it('turns each row into a card with roles, at most three data and a list for screen readers', async () => {
    const { table } = await setup(true);
    expect(table.classList.contains('rt-cards')).toBe(true);
    expect(table.getAttribute('role')).toBe('list');
    expect(table.getAttribute('aria-label')).toBe('Facturas');
    const row = table.tBodies[0].rows[0];
    expect(row.getAttribute('role')).toBe('listitem');
    expect(row.cells[1].classList.contains('rt-titulo')).toBe(true);
    expect(row.cells[1].querySelector('.rt-avatar svg')).not.toBeNull();
    expect(row.cells[2].classList.contains('rt-secundario')).toBe(true);
    expect([...row.cells].filter((c) => c.classList.contains('rt-dato')).length).toBe(3);
    expect(row.cells[6].classList.contains('rt-oculta')).toBe(true);
    expect(row.cells[3].querySelector('.sr-only')?.textContent).toBe('Fecha: ');
    expect(row.tabIndex).toBe(0);
  });

  it('keeps one main action visible and moves the rest to the bottom sheet', async () => {
    const { fixture, table } = await setup(true);
    const row = table.tBodies[0].rows[0];
    expect(row.querySelector('.pay')!.classList.contains('rt-overflow')).toBe(false);
    expect(row.querySelector('.del')!.classList.contains('rt-overflow')).toBe(true);
    const more = row.querySelector<HTMLButtonElement>('.rt-more')!;
    expect(more.getAttribute('aria-label')).toBe('Más acciones de F-1');
    more.click();
    expect(sheet.open).toHaveBeenCalledTimes(1);
    const [, actions] = sheet.open.mock.calls[0] as [string, { label: string; run: () => void }[]];
    expect(actions.map((a) => a.label)).toEqual(['Anular', 'Ver detalle']);
    actions[1].run();
    expect(row.querySelector('.rt-extra')!.classList.contains('rt-bloque')).toBe(true);
    expect(row.querySelector('.rt-expand')!.getAttribute('aria-expanded')).toBe('true');
    actions[1].run();
    expect(row.querySelector('.rt-extra')!.classList.contains('rt-oculta')).toBe(true);
    actions[0].run();
    expect(fixture.componentInstance.deleted()).toBe('F-1');
    expect(fixture.componentInstance.opened()).toBe('');
  });

  it('opens the detail when tapping the card but not when tapping a button', async () => {
    const { fixture, table } = await setup(true);
    const row = table.tBodies[0].rows[1];
    (row.querySelector('.pay') as HTMLButtonElement).click();
    expect(fixture.componentInstance.paid()).toBe('F-2');
    expect(fixture.componentInstance.opened()).toBe('');
    (row.cells[2] as HTMLElement).click();
    expect(fixture.componentInstance.opened()).toBe('F-2');
  });

  it('enters selection mode with a checked box and toggles cards by tapping', async () => {
    const { fixture, table } = await setup(true);
    const [first, second] = [...table.tBodies[0].rows];
    (first.querySelector('input') as HTMLInputElement).click();
    expect(table.classList.contains('rt-selecting')).toBe(true);
    expect(first.classList.contains('rt-selected')).toBe(true);
    (second.cells[2] as HTMLElement).click();
    expect((second.querySelector('input') as HTMLInputElement).checked).toBe(true);
    expect(fixture.componentInstance.opened()).toBe('');
  });

  it('restores the table when the window grows past 768 px', async () => {
    const { fixture, table } = await setup(true);
    mobile.next(false);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(table.classList.contains('rt-cards')).toBe(false);
    expect(table.querySelector('[data-rt-injected], .rt-overflow, [data-rt-auto]')).toBeNull();
    expect(table.tBodies[0].rows[0].hasAttribute('tabindex')).toBe(false);
  });
});
