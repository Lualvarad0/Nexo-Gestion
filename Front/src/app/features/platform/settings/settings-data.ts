import { Injectable, inject } from '@angular/core';
import {
  LucideBell, LucideBuilding2, LucideDatabase, LucideDatabaseBackup, LucideGlobe, LucidePalette, LucidePlugZap, LucideRocket, LucideSend, LucideServer, LucideShieldCheck,
  LucideShieldUser, LucideSlidersHorizontal, type LucideIconData,
} from '@lucide/angular';
import { Api } from '../../../api/core';

export type Place = 'nexo' | 'both' | 'server' | 'aws';
export type Slug =
  | 'general' | 'correo' | 'marca' | 'integraciones' | 'seguridad' | 'soporte' | 'servidor' | 'dominio' | 'base-de-datos' | 'copias' | 'versiones' | 'avisos' | 'preferencias';

export interface SectionInfo {
  slug: Slug;
  /** Nombre del apartado en la API. Sin él, la página es de solo lectura. */
  key?: string;
  group: string;
  title: string;
  text: string;
  /** Encabezado de la página del apartado. */
  heading: string;
  place: Place;
  icon: LucideIconData;
  tone: 'd' | 'a' | 'v' | 't' | 'r';
  /** Lo que alguien escribiría para encontrarlo. */
  words: string;
}

export const PLACES: Record<Place, string> = {
  nexo: 'Se cambia desde Nexo', both: 'Desde Nexo · respaldo en el servidor', server: 'Se cambia en el servidor', aws: 'En la consola de AWS',
};

export const SECTIONS: readonly SectionInfo[] = [
  { slug: 'general', key: 'general', group: 'Plataforma', title: 'General', text: 'Nombre, soporte, zona horaria y moneda', heading: 'Datos de Nexo Gestión que ven tus clientes', place: 'nexo', icon: LucideBuilding2.icon, tone: 'd', words: 'correo de soporte whatsapp dirección web dólar' },
  { slug: 'correo', key: 'mail', group: 'Plataforma', title: 'Correo saliente', text: 'Servidor SMTP, remitente y dominio', heading: 'Invitaciones, recibos, avisos y restablecer contraseña', place: 'both', icon: LucideSend.icon, tone: 'a', words: 'mailpit brevo amazon ses gmail workspace microsoft 365 puerto 25 587 starttls spf dkim dmarc prueba clave responder a plantillas email' },
  { slug: 'marca', key: 'brand', group: 'Plataforma', title: 'Marca', text: 'Logo, color y pie de los correos', heading: 'Cómo se ve Nexo en correos, la pantalla de acceso y los portales de seguimiento', place: 'nexo', icon: LucidePalette.icon, tone: 'v', words: 'imagen desarrollado por cornerstone develop vista previa' },
  { slug: 'integraciones', key: 'integrations', group: 'Plataforma', title: 'Integraciones', text: 'WhatsApp, push, mapas y cobros', heading: 'Servicios que usa toda la plataforma. Cada empresa conecta lo suyo desde su Configuración.', place: 'both', icon: LucidePlugZap.icon, tone: 't', words: 'evolution clave vapid notificaciones openfreemap sri facturación electrónica s3 drive' },
  { slug: 'seguridad', key: 'security', group: 'Seguridad', title: 'Acceso y seguridad', text: '2FA, sesiones, intentos y redes', heading: 'Reglas para todas las cuentas de la plataforma', place: 'nexo', icon: LucideShieldCheck.icon, tone: 'r', words: 'verificación en dos pasos contraseña inactividad bloquear dispositivo nuevo ip permitidas' },
  { slug: 'soporte', key: 'support', group: 'Seguridad', title: 'Modo soporte', text: 'Duración, solo lectura y motivos', heading: 'Cómo entran los superadministradores a una empresa', place: 'nexo', icon: LucideShieldUser.icon, tone: 'r', words: 'avisar al propietario ampliaciones máximo acceso' },
  { slug: 'servidor', key: 'server', group: 'Servidor (AWS)', title: 'Servidor y costos', text: 'Instancia EC2 y crédito gratuito', heading: 'Tu instancia EC2 y cuánto te queda del plan gratuito', place: 'aws', icon: LucideServer.icon, tone: 'a', words: 'amazon disco región presupuesto ssh crédito tamaño' },
  { slug: 'dominio', group: 'Servidor (AWS)', title: 'Dominio y HTTPS', text: 'Dirección y certificado', heading: 'La dirección con la que entran todos', place: 'server', icon: LucideGlobe.icon, tone: 't', words: 'dns caddy ip elástica public_host cambiar-dominio' },
  { slug: 'base-de-datos', group: 'Servidor (AWS)', title: 'Base de datos', text: 'PostgreSQL 18 y mudanza', heading: 'Dónde se guardan los datos de todas las empresas', place: 'server', icon: LucideDatabase.icon, tone: 'v', words: 'migraciones conexiones rls tamaño mudar-bd proveedor' },
  { slug: 'copias', key: 'retention', group: 'Servidor (AWS)', title: 'Copias y retención', text: 'Respaldos, descargas y limpieza', heading: 'Cuándo se respalda y cuánto se guarda cada cosa', place: 'both', icon: LucideDatabaseBackup.icon, tone: 'v', words: 'copia de seguridad restaurar descargar-respaldo auditoría historial espacios de prueba archivadas claves' },
  { slug: 'versiones', group: 'Servidor (AWS)', title: 'Versiones', text: 'Qué corre y cómo publicar', heading: 'Qué versión corre y cómo publicar una nueva', place: 'server', icon: LucideRocket.icon, tone: 'd', words: 'commit subir registros estado volver atrás' },
  { slug: 'avisos', key: 'alerts', group: 'Para ti', title: 'Mis avisos', text: 'Qué te llega y por dónde', heading: 'Solo para ti · los que tienen candado siempre llegan', place: 'nexo', icon: LucideBell.icon, tone: 'd', words: 'push correo horario silencioso resumen diario caída' },
  { slug: 'preferencias', key: 'preferences', group: 'Para ti', title: 'Mis preferencias', text: 'Página de inicio, vista y tema', heading: 'Solo para ti', place: 'nexo', icon: LucideSlidersHorizontal.icon, tone: 't', words: 'compacta oscuro claro ocultar espacios de prueba' },
];

/** Las secciones de una lista agrupadas en su orden. */
export function grouped(list: readonly SectionInfo[]): { label: string; items: SectionInfo[] }[] {
  const groups: { label: string; items: SectionInfo[] }[] = [];
  for (const item of list) {
    if (groups.at(-1)?.label !== item.group) groups.push({ label: item.group, items: [] });
    groups.at(-1)!.items.push(item);
  }
  return groups;
}

const plain = (text: string) => text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();

/** Todas las palabras deben aparecer en el apartado, sin importar tildes. */
export function search(list: readonly SectionInfo[], query: string): readonly SectionInfo[] {
  const words = plain(query).split(/\s+/).filter(Boolean);
  if (!words.length) return list;
  return list.filter((s) => { const text = plain(`${s.group} ${s.title} ${s.text} ${s.heading} ${s.words}`); return words.every((w) => text.includes(w)); });
}

export type Values = Record<string, unknown>;

export interface SectionView {
  section: string; saved: boolean; version: number; updatedAt: string | null; updatedBy: string | null; data: Values; hasSecret: boolean; secretHint: string | null;
}

/** Cuántos ajustes cambian. Un objeto cuenta por cada valor distinto y una lista cuenta como uno. */
export function changesIn(before: unknown, after: unknown): number {
  const object = (v: unknown): v is Values => !!v && typeof v === 'object' && !Array.isArray(v);
  if (object(before) && object(after)) return [...new Set([...Object.keys(before), ...Object.keys(after)])].reduce((sum, key) => sum + changesIn(before[key], after[key]), 0);
  return JSON.stringify(before ?? null) === JSON.stringify(after ?? null) ? 0 : 1;
}

export interface MailInfo {
  source: 'nexo' | 'server'; production: boolean; test: boolean; warnings: string[]; serverHost: string; myEmail: string;
  presets: { key: string; name: string; host: string; port: number; security: string }[];
}
export interface DomainRecords { domain: string; records: { name: string; state: 'ok' | 'warn' | 'missing' | 'unknown'; detail: string }[] }
export interface Integrations {
  whatsApp: { state: 'ok' | 'down' | 'off'; text: string; connected: number; total: number };
  push: { configured: boolean; subscriptions: number };
}
export interface AccessInfo { ip: string | null; myTwoFactor: boolean; adminsWithoutTwoFactor: number; admins: number }
export interface ServerInfo {
  provider: string | null; region: string | null; instance: string | null; memory: string | null; monthlyCost: number | null; creditMonths: number | null;
  diskFreeGb: number; diskTotalGb: number; startedAt: string; lowCredit: number; warnDays: number;
}
export interface DomainInfo { host: string; https: boolean; ip: string | null; certificateIssuer: string | null; certificateExpiresAt: string | null }
export interface DatabaseInfo {
  version: string; location: string; sizeMb: number; connections: number; maxConnections: number; migrations: number; pending: number; lastMigration: string | null; rlsTables: number; rlsActive: boolean;
}
export interface VersionsInfo { version: string; commit: string | null; deployedAt: string | null; previous: { version: string; commit: string | null; at: string }[] }
export interface RetentionInfo {
  backups: { last: { at: string; ok: boolean; text: string } | null; download: { at: string; file: string } | null; reminderDays: number; overdue: boolean };
  hour: number; keep: number; testSpaces: number; archived: number; archivedDue: number;
}

@Injectable({ providedIn: 'root' })
export class SettingsApi {
  private readonly api = inject(Api);
  private readonly root = '/platform/settings';

  values(section: string) { return this.api.get<SectionView>(`${this.root}/values/${section}`); }
  save(section: string, version: number, data: Values, secret: string | null, password: string) {
    return this.api.put<SectionView>(`${this.root}/values/${section}`, { version, data, secret, password });
  }
  reset(section: string, password: string) { return this.api.post<SectionView>(`${this.root}/values/${section}/reset`, { password }); }
  notices() { return this.api.get<{ section: string; text: string }[]>(`${this.root}/notices`); }
  info<T>(name: string) { return this.api.get<T>(`${this.root}/${name}`); }
  tryMail<T>(action: 'connection' | 'test' | 'domain', data: Values, secret: string | null) { return this.api.post<T>(`${this.root}/mail/${action}`, { data, secret }); }
}
