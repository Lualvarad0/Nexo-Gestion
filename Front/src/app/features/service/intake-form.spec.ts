import { describe, expect, it } from 'vitest';
import type { IntakeField, IntakeType } from '../../api/service/intake-api';
import { dynamicControls, pendingBalance, publicFields } from './intake-form';

function type(campos: IntakeField[]): IntakeType {
  return { id: 'type', codigo: 'test', nombre: 'Equipo', icono: 'box', marcasSugeridas: [], accesorios: [],
    danos: [], problemasFrecuentes: [], placeholderModelo: null, campos };
}

const field = (clave: string, formato: IntakeField['formato'], tipo: IntakeField['tipo'] = 'Texto'): IntakeField =>
  ({ clave, etiqueta: clave, formato, tipo, opciones: [], placeholder: null, ayuda: null, obligatorio: true });

describe('Recepción de equipos', () => {
  it('reconstruye los controles al cambiar de tipo y excluye los secretos del borrador', () => {
    const router = type([field('mac', 'Mac'), field('wifi', null, 'Secreto')]);
    const values = { mac: 'AA:BB:CC:00:11:22', wifi: 'secreto' };
    expect(dynamicControls(router, values).getRawValue()).toEqual({ mac: values.mac, wifi: '' });
    expect(publicFields(router, values)).toEqual({ mac: values.mac });
    expect(dynamicControls(type([field('imei', 'Imei')]), values).getRawValue()).toEqual({ imei: '' });
  });

  it.each([
    ['Mac', 'AA-BB-CC-00-11-22', 'AA-BB:CC-00-11-22'],
    ['Ipv4', '192.168.1.1', '256.168.1.1'],
    ['Imei', '490154203237518', '490154203237519'],
  ] as const)('valida %s', (format, valid, invalid) => {
    const control = dynamicControls(type([field('dato', format)])).controls['dato'];
    control.setValue(valid);
    expect(control.valid).toBe(true);
    control.setValue(invalid);
    expect(control.hasError('format')).toBe(true);
  });

  it('calcula el saldo en centavos, permite coma y limita el saldo a cero', () => {
    expect(pendingBalance('100,35', '30.11', false)).toBe(70.24);
    expect(pendingBalance('12', '13', false)).toBe(0);
    expect(pendingBalance('12', '0', true)).toBe(0);
  });
});
