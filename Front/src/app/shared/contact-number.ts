export function contactNumber(phone: string | null): string {
  const digits = phone?.replace(/\D/g, '').replace(/^00/, '').replace(/^0/, '593') ?? '';
  return /^[1-9]\d{7,14}$/.test(digits) ? '+' + digits : '';
}
