import { HttpErrorResponse } from '@angular/common/http';
import type { ServiceStatus } from '../../interfaces/service';

const TONES = ['blue', 'amber', 'violet', 'green', 'red', 'teal'];
const byDay = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Guayaquil', year: 'numeric', month: '2-digit', day: '2-digit' });
const formatDate = new Intl.DateTimeFormat('es-EC', { timeZone: 'America/Guayaquil', day: '2-digit', month: '2-digit', year: 'numeric' });

export const ORDER_TONES: Record<ServiceStatus, string> = {
  Received: 'blue', Diagnosing: 'blue', PendingApproval: 'amber', Repairing: 'violet',
  ReadyForDelivery: 'green', Delivered: 'teal',
};

export function initials(name: string): string {
  const words = name.trim().split(/\s+/u).filter(Boolean);
  return words.slice(0, 2).map(word => Array.from(word)[0]).join('').toLocaleUpperCase('es') || '?';
}

export function avatarTone(id: string): string {
  let hash = 0;
  for (const char of id) hash = (hash * 31 + char.charCodeAt(0)) >>> 0;
  return TONES[hash % TONES.length];
}

export function whatsapp(phone: string | null): string | null {
  if (!phone) return null;
  let digits = phone.split(/\b(?:ext|anexo)\b/i)[0].replace(/\D/g, '').replace(/^00/, '');
  if (digits.startsWith('0')) digits = '593' + digits.slice(1);
  else if (!digits.startsWith('593') && digits.length >= 8 && digits.length <= 9) digits = '593' + digits;
  return /^593[2-79]\d{7,8}$/.test(digits) ? `https://wa.me/${digits}` : null;
}

export function telephone(phone: string | null): string | null {
  const digits = phone?.split(/\b(?:ext|anexo)\b/i)[0].replace(/[^+0-9]/g, '');
  return digits && /^\+?[0-9]{5,15}$/.test(digits) ? `tel:${digits}` : null;
}

export function daysSince(date: string): number {
  return Math.max(0, Math.round((Date.parse(byDay.format(new Date())) - Date.parse(byDay.format(new Date(date)))) / 86400000));
}

export function relativeDate(date: string): string {
  const days = daysSince(date);
  if (!days) return 'Hoy';
  if (days === 1) return 'Ayer';
  if (days <= 30) return `Hace ${days} días`;
  return formatDate.format(new Date(date));
}

export function saveWorkbook(file: Blob, name: string): void {
  const url = URL.createObjectURL(file);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = name;
  anchor.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function apiMessage(error: unknown, fallback: string): string {
  if (error instanceof HttpErrorResponse && typeof error.error?.detail === 'string') return error.error.detail;
  return fallback;
}

