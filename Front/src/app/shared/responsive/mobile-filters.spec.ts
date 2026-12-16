import { BreakpointObserver } from '@angular/cdk/layout';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { BehaviorSubject, map } from 'rxjs';
import { accumulatePages, type PageChunk } from './load-more';
import { FiltersExtra, ListSearch, MobileFilters } from './mobile-filters';

@Component({
  imports: [MobileFilters, ListSearch, FiltersExtra],
  template: `
    <main>
      <div class="filters" nxMobileFilters>
        <div class="field" nxListSearch><label for="q">Buscar</label><input id="q" class="input" /></div>
        <select class="estado"><option value="">Todos</option><option value="a">Activos</option></select>
        <div class="chips" role="group"><button class="chip on">Todos</button><button class="chip">Persona</button></div>
      </div>
      <div class="chips extra" nxFiltersExtra><button class="chip" aria-pressed="false">Datos incompletos</button></div>
    </main>
  `,
})
class Host {}

describe('MobileFilters', () => {
  const setup = async (isMobile: boolean) => {
    const mobile = new BehaviorSubject(isMobile);
    TestBed.configureTestingModule({
      providers: [{ provide: BreakpointObserver, useValue: { observe: () => mobile.pipe(map((matches) => ({ matches, breakpoints: {} }))) } }],
    });
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();
    return { fixture, mobile, root: fixture.nativeElement as HTMLElement };
  };

  it('keeps the filters in place on desktop', async () => {
    const { root } = await setup(false);
    expect(root.querySelector('.mf-bar')).toBeNull();
    expect(root.querySelector('.filters')!.classList.contains('mf-sheet')).toBe(false);
  });

  it('moves the search to a fixed bar and the filters to a bottom sheet with an active count', async () => {
    const { fixture, mobile, root } = await setup(true);
    const bar = root.querySelector('.mf-bar')!;
    expect(bar.querySelector('#q')).not.toBeNull();
    const sheet = root.querySelector<HTMLElement>('.filters')!;
    expect(sheet.classList.contains('mf-sheet')).toBe(true);
    expect(sheet.querySelector('.extra')).not.toBeNull();
    expect(sheet.hasAttribute('inert')).toBe(true);
    const button = bar.querySelector<HTMLButtonElement>('.mf-button')!;
    expect(button.textContent).toBe('Filtros');

    button.click();
    expect(sheet.classList.contains('mf-open')).toBe(true);
    expect(button.getAttribute('aria-expanded')).toBe('true');
    const select = sheet.querySelector<HTMLSelectElement>('select')!;
    select.selectedIndex = 1;
    select.dispatchEvent(new Event('change', { bubbles: true }));
    sheet.querySelector<HTMLButtonElement>('.extra .chip')!.setAttribute('aria-pressed', 'true');
    sheet.dispatchEvent(new Event('input', { bubbles: true }));
    expect(button.textContent).toBe('Filtros (2)');

    sheet.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(sheet.classList.contains('mf-open')).toBe(false);

    mobile.next(false);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(root.querySelector('.mf-bar')).toBeNull();
    expect(sheet.querySelector('#q')).not.toBeNull();
    expect(sheet.querySelector('.extra')).toBeNull();
    expect(sheet.hasAttribute('inert')).toBe(false);
  });
});

describe('accumulatePages', () => {
  it('appends next pages and starts over on the first page', () => {
    const page = signal<PageChunk<number> | undefined>({ items: [1, 2], first: true });
    const items = TestBed.runInInjectionContext(() => accumulatePages(() => page()));
    expect(items()).toEqual([1, 2]);
    page.set({ items: [3], first: false });
    expect(items()).toEqual([1, 2, 3]);
    page.set({ items: [9], first: true });
    expect(items()).toEqual([9]);
  });
});
