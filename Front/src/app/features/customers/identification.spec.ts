import { describe, it, expect } from 'vitest';
import { checkDocument, type IdentificationType } from './identification';

describe('Validación de identificación', () => {
  const cases: [IdentificationType, string, boolean, boolean][] = [
    ['Cedula', '0912345675', true, false],
    ['Cedula', '0912345674', false, false],
    ['Cedula', '3012345678', true, false],
    ['Cedula', '0012345675', false, false],
    ['Cedula', '2512345675', false, false],
    ['Cedula', '091234567A', false, false],
    ['Cedula', '0962345675', false, false],
    ['RucNatural', '0912345675001', true, false],
    ['RucNatural', '0912345674001', false, false],
    ['RucNatural', '0912345675000', false, false],
    ['Ruc', '0992345675001', true, false],
    ['Ruc', '0992345674001', true, true],
    ['Ruc', '0992345675000', false, false],
    ['Ruc', '0982345675001', false, false],
    ['Ruc', '1760001550001', true, false],
    ['Ruc', '1760001540001', true, true],
    ['Ruc', '1760001550000', false, false],
    ['ConsumidorFinal', '9999999999999', true, false],
    ['ConsumidorFinal', '9999999999998', false, false],
    ['Pasaporte', 'ABC123', true, false],
    ['Exterior', 'R123', true, false],
  ];
  it.each(cases)('%s %s', (type, number, valida, advertencia) => {
    expect(checkDocument(type, number)).toMatchObject({ valida, advertencia });
  });
});
