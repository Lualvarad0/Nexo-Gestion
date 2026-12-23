import { Pipe, PipeTransform } from '@angular/core';

const shortDate = new Intl.DateTimeFormat('es-EC', { dateStyle: 'short' });

@Pipe({ name: 'platformRelativeDate' })
export class PlatformRelativeDate implements PipeTransform {
  transform(value: string | null | undefined): string {
    if (!value) return 'Nunca';
    const date = new Date(value);
    const minutes = Math.max(0, Math.floor((Date.now() - date.getTime()) / 60_000));
    if (minutes < 1) return 'hace un momento';
    if (minutes < 60) return `hace ${minutes} min`;
    const hours = Math.floor(minutes / 60);
    if (hours < 24) return `hace ${hours} h`;
    const days = Math.floor(hours / 24);
    if (days === 1) return 'ayer';
    return days <= 30 ? `hace ${days} días` : shortDate.format(date);
  }
}
