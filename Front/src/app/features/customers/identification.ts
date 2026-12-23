export type IdentificationType = 'Cedula' | 'RucNatural' | 'Ruc' | 'Pasaporte' | 'Exterior' | 'ConsumidorFinal';
export interface DocumentCheck { valida: boolean; advertencia: boolean; mensaje: string | null }
const finalNumber = '9999999999999';
const ok: DocumentCheck = { valida: true, advertencia: false, mensaje: null };
const error = (mensaje: string): DocumentCheck => ({ valida: false, advertencia: false, mensaje });

export function inferDocument(number: string): IdentificationType {
  if (number === finalNumber) return 'ConsumidorFinal';
  if (number.length === 13) return /[69]/.test(number[2]) ? 'Ruc' : 'RucNatural';
  return 'Cedula';
}

export function checkDocument(type: IdentificationType, value: string): DocumentCheck {
  const n = value.trim();
  if (type === 'ConsumidorFinal') return n === finalNumber ? ok : error('Usa 9999999999999 para consumidor final.');
  if (n === finalNumber) return error('Selecciona Consumidor final.');
  if (type === 'Pasaporte' || type === 'Exterior') {
    return n.length && n.length <= 40 ? ok : error('Escribe una identificación de hasta 40 caracteres.');
  }
  const length = type === 'Cedula' ? 10 : 13;
  if (n.length !== length || !/^\d+$/.test(n)) return error(`Escribe ${length} dígitos.`);
  const province = Number(n.slice(0, 2));
  if (!(province >= 1 && province <= 24 || province === 30)) return error('Código de provincia no válido.');
  if (type !== 'Ruc') {
    if (Number(n[2]) > 5) return error('El tercer dígito debe ser menor que 6.');
    if (length === 13 && n.endsWith('000')) return error('Establecimiento no válido.');
    let sum = 0;
    for (let i = 0; i < 9; i++) {
      const product = Number(n[i]) * (i % 2 === 0 ? 2 : 1);
      sum += product > 9 ? product - 9 : product;
    }
    return (10 - sum % 10) % 10 === Number(n[9]) ? ok : error('Dígito verificador no válido.');
  }
  if (!/[69]/.test(n[2])) return error('El tercer dígito debe ser 6 o 9.');
  const government = n[2] === '6';
  if (n.endsWith(government ? '0000' : '000')) return error('Establecimiento no válido.');
  const weights = government ? [3,2,7,6,5,4,3,2] : [4,3,2,7,6,5,4,3,2];
  const sum = weights.reduce((total, weight, index) => total + weight * Number(n[index]), 0);
  return (11 - sum % 11) % 11 === Number(n[weights.length]) ? ok : {
    valida: true, advertencia: true,
    mensaje: 'No pudimos comprobar el dígito verificador. Algunos RUC recientes no lo cumplen: confírmalo con el cliente.',
  };
}
