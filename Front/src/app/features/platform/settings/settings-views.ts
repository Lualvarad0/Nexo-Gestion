import type { Type } from '@angular/core';
import type { Slug } from './settings-data';

/** Página de cada apartado. Se cargan al abrirlas. */
export const VIEWS: Record<Slug, () => Promise<Type<unknown>>> = {
  general: () => import('./general-section').then((m) => m.GeneralSection),
  marca: () => import('./brand-section').then((m) => m.BrandSection),
  seguridad: () => import('./security-section').then((m) => m.SecuritySection),
  soporte: () => import('./support-section').then((m) => m.SupportSection),
  avisos: () => import('./alerts-section').then((m) => m.AlertsSection),
  preferencias: () => import('./preferences-section').then((m) => m.PreferencesSection),
  correo: () => import('./mail-section').then((m) => m.MailSection),
  integraciones: () => import('./integrations-section').then((m) => m.IntegrationsSection),
  servidor: () => import('./server-section').then((m) => m.ServerSection),
  dominio: () => import('./domain-section').then((m) => m.DomainSection),
  'base-de-datos': () => import('./database-section').then((m) => m.DatabaseSection),
  versiones: () => import('./versions-section').then((m) => m.VersionsSection),
  copias: () => import('./backups-section').then((m) => m.BackupsSection),
};
