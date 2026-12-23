import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormsModule, NgModel } from '@angular/forms';
import { By } from '@angular/platform-browser';
import { DateField } from './date-field';
import { addDays, addMonths, isIso, mask, parse, today, weekday } from './date-math';
import { limitError, limitsOf, rangeShortcuts, shortcutsOf, type DateRule } from './date-rules';
import { holidayName } from './holidays';

const NOW = '2026-12-23';

describe('fechas sin hora', () => {
  it('usa el día de Ecuador aunque en UTC ya sea mañana', () => {
    expect(today(new Date('2026-12-24T04:59:59Z'))).toBe('2026-12-23');
    expect(today(new Date('2026-12-24T05:00:00Z'))).toBe('2026-12-24');
    expect(today(new Date('2027-01-01T03:00:00Z'))).toBe('2026-12-31');
  });

  it('suma días y meses sin saltarse ninguno', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2024-02-28', 1)).toBe('2024-02-29');
    expect(addMonths('2026-08-31', 6)).toBe('2027-02-28');
    expect(addMonths('2026-01-15', -1)).toBe('2025-12-15');
    expect(weekday('2026-12-23')).toBe(2);
  });

  it('rechaza las fechas que no existen', () => {
    expect(parse('31/02/2026')).toBeNull();
    expect(parse('29/02/2025')).toBeNull();
    expect(parse('29/02/2024')).toBe('2024-02-29');
    expect(parse('5/3/2026')).toBeNull();
    expect(isIso('2026-13-01')).toBe(false);
  });

  it('pone las barras mientras se escribe', () => {
    expect(mask('1403')).toBe('14/03');
    expect(mask('14032025')).toBe('14/03/2025');
    expect(mask('5/')).toBe('05/');
    expect(mask('5/3/2026')).toBe('05/03/2026');
    expect(mask('2026-12-25')).toBe('25/12/2026');
    expect(mask('ab1c2')).toBe('12');
  });

  it('marca los feriados de Ecuador con su traslado', () => {
    expect(holidayName('2026-12-25')).toBe('Navidad');
    expect(holidayName('2026-04-03')).toBe('Viernes Santo');
    expect(holidayName('2026-02-16')).toBe('Carnaval');
    // El 24 de mayo de 2026 es domingo y pasa al lunes.
    expect(holidayName('2026-05-24')).toBeUndefined();
    expect(holidayName('2026-05-25')).toBe('Batalla de Pichincha');
    expect(holidayName('2026-12-23')).toBeUndefined();
  });
});

describe('límites por tipo de fecha', () => {
  it.each<[DateRule, string, string]>([
    ['nacimiento', '1926-12-23', NOW], ['compra', '2000-01-01', NOW], ['caja', '2026-11-01', NOW], ['entrega', NOW, '2027-06-23'],
    ['visita', NOW, '2027-03-23'], ['plazo', NOW, '2031-12-23'], ['reporte', '2020-01-01', NOW],
  ])('%s va de %s a %s', (rule, min, max) => {
    const limits = limitsOf(rule, NOW);
    expect(limits).toEqual({ min, max });
    expect(limitError(min, limits, NOW)).toBeNull();
    expect(limitError(max, limits, NOW)).toBeNull();
    expect(limitError(addDays(min, -1), limits, NOW)).not.toBeNull();
    expect(limitError(addDays(max, 1), limits, NOW)).not.toBeNull();
  });

  it('explica por qué no se puede', () => {
    expect(limitError('2026-12-24', limitsOf('compra', NOW), NOW)).toBe('No puede ser una fecha futura');
    expect(limitError('2026-12-22', limitsOf('entrega', NOW), NOW)).toBe('No puede ser una fecha pasada');
    expect(limitError('2027-06-24', limitsOf('entrega', NOW), NOW)).toBe('Máximo 23/06/2027');
    expect(limitError('1999-12-31', limitsOf('compra', NOW), NOW)).toBe('Mínimo 01/01/2000');
  });

  it('los atajos caen dentro de los límites', () => {
    expect(shortcutsOf('visita', NOW).map((s) => s.date)).toEqual(['2026-12-24', '2026-12-28']);
    expect(rangeShortcuts(NOW).find((s) => s.label === 'Mes pasado')).toEqual({ label: 'Mes pasado', from: '2026-11-01', to: '2026-11-30' });
    expect(rangeShortcuts('2027-01-10').find((s) => s.label === 'Mes pasado')).toEqual({ label: 'Mes pasado', from: '2026-12-01', to: '2026-12-31' });
  });
});

@Component({ imports: [DateField, FormsModule], template: '<nx-date-field [rule]="rule()" [required]="required()" [(ngModel)]="value" />' })
class Host {
  readonly rule = signal<DateRule>('compra');
  readonly required = signal(false);
  value = '';
}

describe('campo de fecha', () => {
  async function open(value = '', rule: DateRule = 'compra', required = false) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.value = value;
    fixture.componentInstance.rule.set(rule);
    fixture.componentInstance.required.set(required);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const box = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    const write = (text: string) => { box.value = text; box.setSelectionRange(text.length, text.length); box.dispatchEvent(new Event('input')); fixture.detectChanges(); };
    const model = fixture.debugElement.query(By.directive(NgModel)).injector.get(NgModel);
    return { fixture, box, write, model, error: () => fixture.nativeElement.querySelector('.bad')?.textContent as string | undefined };
  }

  it('muestra dd/mm/aaaa y guarda ISO', async () => {
    const { fixture, box, write } = await open('2025-03-14');
    expect(box.value).toBe('14/03/2025');
    write('01022024');
    expect(box.value).toBe('01/02/2024');
    expect(fixture.componentInstance.value).toBe('2024-02-01');
    write('');
    expect(fixture.componentInstance.value).toBe('');
  });

  it('avisa de una fecha inexistente y no la da por buena', async () => {
    const { fixture, box, write, model, error } = await open('', 'compra', true);
    write('31/02/2024');
    expect(error()).toBe('Esa fecha no existe');
    expect(box.getAttribute('aria-invalid')).toBe('true');
    box.dispatchEvent(new Event('blur'));
    expect(fixture.componentInstance.value).toBe('');
    expect(model.valid).toBe(false);
  });

  it('si es opcional, una fecha a medias no se guarda en blanco sin avisar', async () => {
    const { fixture, box, write, error } = await open();
    write('12/0');
    expect(error()).toBeUndefined();
    box.dispatchEvent(new Event('blur'));
    fixture.detectChanges();
    expect(error()).toContain('Escribe la fecha completa');
    expect(fixture.componentInstance.value).toBe('12/0');
  });

  it('no acepta futura en «pasada» ni pasada en «futura»', async () => {
    const past = await open('', 'compra');
    past.write(addDays(today(), 1));
    expect(past.error()).toBe('No puede ser una fecha futura');
    expect(past.model.valid).toBe(false);
    const future = await open('', 'entrega');
    future.write(addDays(today(), -1));
    expect(future.error()).toBe('No puede ser una fecha pasada');
  });

  it('una fecha ya guardada fuera de los límites no obliga a cambiarla', async () => {
    const { model, error } = await open('2024-01-10', 'plazo');
    expect(error()).toBeUndefined();
    expect(model.valid).toBe(true);
  });
});
