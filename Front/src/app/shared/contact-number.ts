/** Celular de Ecuador (09…, 9… o 593…) o internacional con +. Mismas reglas que la API. */
export function isMobile(phone: string): boolean {
  let digits = phone.replace(/\D/g, '');
  if (/^09\d{8}$/.test(digits)) digits = digits.slice(1);
  if (/^9\d{8}$/.test(digits)) return true;
  if (digits.startsWith('593')) return /^5939\d{8}$/.test(digits);
  return phone.trim().startsWith('+') && /^[1-9]\d{7,14}$/.test(digits);
}

export function contactNumber(phone: string | null): string {
  const digits = phone?.replace(/\D/g, '').replace(/^00/, '').replace(/^0/, '593') ?? '';
  return /^[1-9]\d{7,14}$/.test(digits) ? '+' + digits : '';
}
