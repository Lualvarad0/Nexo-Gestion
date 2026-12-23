const dollars = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export const orderMoney = (value: number) => '$' + dollars.format(value);

export function readAmount(text: string): number {
  const raw = text.trim().replace(/^\$\s*/, '');
  const value = /^\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?$/.test(raw) ? raw.replaceAll('.', '') : raw;
  return /^\d+(?:[.,]\d{1,2})?$/.test(value) ? Number(value.replace(',', '.')) : NaN;
}
