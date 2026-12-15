import { checkDocument, inferDocument } from '../customers/identification';
import { FormControl, FormRecord, Validators, type ValidatorFn } from '@angular/forms';
import type { IntakeField, IntakeType } from '../../api/service/intake-api';

export const PHOTO_LABELS = ['Frontal', 'Etiqueta de serie', 'Daños', 'Trasera', 'Otra'] as const;
export type PhotoLabel = (typeof PHOTO_LABELS)[number];

export function decimalAmount(value: string): number | null {
  const normalized = value.trim();
  return /^\d+(?:[.,]\d{1,2})?$/.test(normalized) ? Number(normalized.replace(',', '.')) : null;
}

export function pendingBalance(estimate: string, advance: string, paid: boolean): number {
  if (paid) return 0;
  return Math.max(0, Math.round(((decimalAmount(estimate) ?? 0) - (decimalAmount(advance) ?? 0)) * 100) / 100);
}

export function validImei(value: string): boolean {
  if (!/^\d{15}$/.test(value)) return false;
  return Array.from(value).reduce((sum, digit, index) => {
    const weighted = Number(digit) * (index % 2 ? 2 : 1);
    return sum + (weighted > 9 ? weighted - 9 : weighted);
  }, 0) % 10 === 0;
}

export function validEcuadorDocument(value: string): boolean {
  return checkDocument(inferDocument(value.trim()), value).valida;
}

function fieldValidator(field: IntakeField): ValidatorFn {
  return control => {
    const value = String(control.value ?? '').trim();
    if (!value) return field.obligatorio ? { required: true } : null;
    if (field.tipo === 'Seleccion' && !field.opciones.includes(value)) return { format: true };
    if (field.tipo === 'Numero' && decimalAmount(value) === null) return { format: true };
    if (field.formato === 'Mac' && !/^[\da-f]{2}([:-])(?:[\da-f]{2}\1){4}[\da-f]{2}$/i.test(value)) return { format: true };
    if (field.formato === 'Ipv4') {
      const parts = value.split('.');
      if (parts.length !== 4 || parts.some(part => !/^\d{1,3}$/.test(part) || Number(part) > 255)) return { format: true };
    }
    if (field.formato === 'Imei' && !validImei(value)) return { format: true };
    return null;
  };
}

export function dynamicControls(type?: IntakeType, values: Record<string, string> = {}): FormRecord<FormControl<string>> {
  const record = new FormRecord<FormControl<string>>({});
  for (const field of type?.campos ?? []) {
    record.addControl(field.clave, new FormControl(field.tipo === 'Secreto' ? '' : values[field.clave] ?? '',
      { nonNullable: true, validators: [fieldValidator(field), Validators.maxLength(500)] }));
  }
  return record;
}

export function publicFields(type: IntakeType | undefined, values: Record<string, string>): Record<string, string> {
  return Object.fromEntries((type?.campos ?? []).filter(field => field.tipo !== 'Secreto')
    .map(field => [field.clave, values[field.clave] ?? '']));
}

export function deliveryDate(today: string, days: number): string {
  return new Date(Date.parse(today) + days * 86400000).toISOString().slice(0, 10);
}

export async function preparePhoto(file: File): Promise<Blob> {
  const heic = /\.(heic|heif)$/i.test(file.name) || /^image\/hei[cf]$/i.test(file.type);
  const accepted = ['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || heic;
  if (!accepted || file.size <= 0 || file.size > 10 * 1024 * 1024)
    throw new Error('Usa fotos JPEG, PNG, WebP o HEIC de hasta 10 MB.');
  if (heic) return file;
  const bitmap = await createImageBitmap(file);
  try {
    const scale = Math.min(1, 1600 / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.max(1, Math.round(bitmap.width * scale));
    canvas.height = Math.max(1, Math.round(bitmap.height * scale));
    const context = canvas.getContext('2d');
    if (!context) return file;
    context.fillStyle = '#fff';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    return await new Promise<Blob>(resolve => canvas.toBlob(blob => resolve(blob ?? file), 'image/jpeg', .8));
  } finally { bitmap.close(); }
}
