import {
  LucideBattery, LucideBox, LucideBoxes, LucideCable, LucideDroplet, LucideFan, LucideHammer, LucideHardDrive, LucideLaptop,
  LucideMemoryStick, LucideMonitor, LucidePackage, LucidePlug, LucideRouter, LucideSprayCan, LucideThermometer, LucideWrench,
  type LucideIconData,
} from '@lucide/angular';
import type {
  ArticleRow, ItemKind, LoanDestination, LocationType, MovementType, UnitOfMeasure, WorkshopToolStatus,
} from '../../../interfaces/inventory/workshop-contracts';

export type Tone = 'blue' | 'amber' | 'violet' | 'green' | 'red' | 'teal' | 'gray';

const UNITS: Record<UnitOfMeasure, [string, string]> = {
  Unit: ['unidad', 'unidades'],
  Meter: ['metro', 'metros'],
  Liter: ['litro', 'litros'],
  Milliliter: ['mililitro', 'mililitros'],
  Gram: ['gramo', 'gramos'],
  Syringe: ['jeringa', 'jeringas'],
  Can: ['lata', 'latas'],
  Roll: ['rollo', 'rollos'],
  Box: ['caja', 'cajas'],
};

const SHORT: Partial<Record<UnitOfMeasure, string>> = { Meter: 'm', Liter: 'L', Milliliter: 'ml', Gram: 'g' };

export const UNIT_OPTIONS = Object.keys(UNITS) as UnitOfMeasure[];

/** Cantidad sin ceros de más: 2, 0.25, 1.4. */
export function qty(value: number): string {
  return Number(value.toFixed(3)).toLocaleString('es-EC', { maximumFractionDigits: 3 });
}

/** «1 unidad», «0.25 jeringa», «1.4 litros», «12 metros». Solo 1 va en singular (y las fracciones menores a 1). */
export function withUnit(value: number, unit: UnitOfMeasure): string {
  const [one, many] = UNITS[unit];
  return `${qty(value)} ${Math.abs(value) === 1 || (Math.abs(value) < 1 && value !== 0) ? one : many}`;
}

/** Abreviatura para espacios cortos («30 m en kits»). */
export function shortUnit(value: number, unit: UnitOfMeasure): string {
  return SHORT[unit] ? `${qty(value)} ${SHORT[unit]}` : withUnit(value, unit);
}

export function unitName(unit: UnitOfMeasure, plural = false): string {
  return UNITS[unit][plural ? 1 : 0];
}

export function money(value: number | null | undefined): string {
  return value === null || value === undefined
    ? '—'
    : value.toLocaleString('es-EC', { style: 'currency', currency: 'USD', minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

export const KIND_LABEL: Record<ItemKind, string> = {
  SaleProduct: 'Producto de venta',
  SparePart: 'Repuesto',
  Supply: 'Insumo',
  Tool: 'Herramienta',
};

export const KIND_TONE: Record<ItemKind, Tone> = { SaleProduct: 'violet', SparePart: 'blue', Supply: 'teal', Tool: 'amber' };

/** Etiqueta de tipo como en la maqueta: «Repuesto», «Insumo · se cobra por metro», «Insumo · costo interno». */
export function kindTag(item: Pick<ArticleRow, 'tipo' | 'seCobraPorUnidad' | 'unidad'>): { text: string; tone: Tone } {
  if (item.tipo !== 'Supply') return { text: KIND_LABEL[item.tipo], tone: KIND_TONE[item.tipo] };
  return item.seCobraPorUnidad
    ? { text: `Insumo · se cobra por ${unitName(item.unidad)}`, tone: 'teal' }
    : { text: 'Insumo · costo interno', tone: 'gray' };
}

const ICON_MAP: Record<string, LucideIconData> = {
  'hard-drive': LucideHardDrive.icon,
  battery: LucideBattery.icon,
  monitor: LucideMonitor.icon,
  laptop: LucideLaptop.icon,
  fan: LucideFan.icon,
  router: LucideRouter.icon,
  plug: LucidePlug.icon,
  cable: LucideCable.icon,
  thermometer: LucideThermometer.icon,
  droplet: LucideDroplet.icon,
  'spray-can': LucideSprayCan.icon,
  memory: LucideMemoryStick.icon,
  box: LucideBox.icon,
};

export const ICON_CHOICES = Object.keys(ICON_MAP);

export function itemIcon(icon: string | null, kind: ItemKind): LucideIconData {
  if (icon && ICON_MAP[icon]) return ICON_MAP[icon];
  return kind === 'Tool' ? LucideWrench.icon : kind === 'Supply' ? LucidePackage.icon : kind === 'SparePart' ? LucideBox.icon : LucideBoxes.icon;
}

export const TOOL_ICON = LucideHammer.icon;

export const MOVEMENT_LOOK: Record<MovementType, { text: string; tone: Tone }> = {
  Entry: { text: 'Entrada por compra', tone: 'green' },
  Return: { text: 'Devolución', tone: 'green' },
  ServiceUse: { text: 'Usado en orden', tone: 'red' },
  SupplyUse: { text: 'Consumo de insumo', tone: 'red' },
  Sale: { text: 'Vendido', tone: 'red' },
  Exit: { text: 'Salida', tone: 'red' },
  Transfer: { text: 'Traspaso', tone: 'blue' },
  Reserve: { text: 'Reservado', tone: 'violet' },
  ReleaseReservation: { text: 'Reserva liberada', tone: 'violet' },
  Adjustment: { text: 'Ajuste', tone: 'amber' },
};

export function toolLook(status: WorkshopToolStatus, overdue: boolean): { text: string; tone: Tone } {
  if (overdue) return { text: 'Devolución vencida', tone: 'red' };
  switch (status) {
    case 'Available': return { text: 'Disponible', tone: 'green' };
    case 'Assigned': case 'Overdue': return { text: 'Asignada', tone: 'blue' };
    case 'InField': return { text: 'En campo', tone: 'blue' };
    case 'Maintenance': return { text: 'En mantenimiento', tone: 'amber' };
    default: return { text: 'Dada de baja', tone: 'gray' };
  }
}

export const DESTINATION_LABEL: Record<LoanDestination, string> = { Store: 'Tienda', Visit: 'Visita', Vehicle: 'Vehículo' };

export function isKit(type: LocationType): boolean {
  return type === 'TechnicianKit';
}

/** «Bodega Central · 30 m en kits». */
export function whereIs(item: ArticleRow): string {
  const fixed = item.ubicaciones.filter((u) => !isKit(u.tipo) && u.cantidad !== 0);
  const kits = item.ubicaciones.filter((u) => isKit(u.tipo)).reduce((sum, u) => sum + u.cantidad, 0);
  const parts: string[] = [];
  if (fixed.length === 1) parts.push(fixed[0].nombre);
  else if (fixed.length > 1) parts.push(`${fixed[0].nombre} y ${fixed.length - 1} más`);
  if (kits > 0) parts.push(`${shortUnit(kits, item.unidad)} en kits`);
  return parts.join(' · ') || '—';
}

export function initials(name: string | null): string {
  return (name ?? '?').split(' ').filter(Boolean).slice(0, 2).map((p) => p[0]?.toUpperCase()).join('');
}

/** Fecha de solo día (yyyy-MM-dd) en formato corto «7 dic». */
export function shortDay(value: string | null): string {
  if (!value) return '—';
  const [y, m, d] = value.split('-').map(Number);
  return new Date(y, m - 1, d).toLocaleDateString('es-EC', { day: 'numeric', month: 'short' }).replace('.', '');
}

export function todayIso(offsetDays = 0): string {
  const date = new Date();
  date.setDate(date.getDate() + offsetDays);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

/** Descarga un CSV que Excel abre directamente (UTF-8 con BOM y «;» como separador, como usa Excel en español). */
export function downloadCsv(fileName: string, headers: string[], rows: (string | number | null)[][]): void {
  const cell = (v: string | number | null) => {
    const text = v === null ? '' : typeof v === 'number' ? String(v).replace('.', ',') : v;
    return /[;"\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
  };
  const csv = '﻿' + [headers, ...rows].map((r) => r.map(cell).join(';')).join('\r\n');
  const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
  const link = Object.assign(document.createElement('a'), { href: url, download: fileName });
  link.click();
  URL.revokeObjectURL(url);
}
