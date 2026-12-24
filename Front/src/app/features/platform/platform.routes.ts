import { type ActivatedRouteSnapshot, Router, Routes, type UrlSegment } from '@angular/router';
import { inject } from '@angular/core';
import { SECTIONS } from './settings/settings-data';
import { confirmUnsavedChanges } from '../../shared/unsaved-changes.guard';

const companyPage = () => import('./platform-company-page').then(m => m.PlatformCompanyPage);

/** Portada y apartados son la misma página: así se conserva lo escrito en el buscador. */
const settingsMatcher = (segments: UrlSegment[]) => segments[0]?.path === 'configuracion' && segments.length <= 2
  ? { consumed: segments, posParams: segments[1] ? { apartado: segments[1] } : ({} as Record<string, UrlSegment>) } : null;
const settingsSection = (route: ActivatedRouteSnapshot) => SECTIONS.find((s) => s.slug === route.paramMap.get('apartado'));

export const PLATFORM_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'panel' },
  {
    path: 'panel',
    title: 'Panel de plataforma · Nexo Gestión',
    loadComponent: () => import('./panel/panel-page').then((m) => m.PlatformDashboardPage),
  },
  {
    path: 'empresas',
    title: 'Empresas · Nexo Gestión',
    loadComponent: () => import('./companies-page').then((m) => m.CompaniesPage),
  },
  { path: 'empresas/:company', pathMatch: 'full', title: 'Administrar empresa · Nexo Gestión', loadComponent: companyPage },
  ...['equipo', 'invitaciones', 'historial'].map(tab => ({
    path: 'empresas/:company/' + tab, data: { tab }, title: 'Administrar empresa · Nexo Gestión', loadComponent: companyPage,
  })),
  {
    path: 'control',
    pathMatch: 'full', redirectTo: 'estado',
  },
  {
    path: 'estado',
    title: 'Estado del sistema · Nexo Gestión',
    loadComponent: () => import('./platform-status-page').then(m => m.PlatformStatusPage),
  },
  {
    path: 'planes',
    title: 'Planes y límites · Nexo Gestión',
    loadComponent: () => import('./plans/plans-page').then(m => m.PlansPage),
  },
  {
    path: 'contrasenas',
    pathMatch: 'full', redirectTo: 'usuarios',
  },
  {
    path: 'usuarios',
    title: 'Usuarios · Nexo Gestión',
    loadComponent: () => import('./password-admin-page').then(m => m.PasswordAdminPage),
  },
  {
    path: 'facturacion',
    title: 'Facturación · Nexo Gestión',
    loadComponent: () => import('./platform-billing-page').then(m => m.PlatformBillingPage),
  },
  {
    path: 'crear',
    title: 'Crear espacio · Nexo Gestión',
    loadComponent: () => import('./create-company-page').then((m) => m.CreateCompanyPage),
  },
  {
    path: 'invitaciones',
    title: 'Invitaciones de propietarios · Nexo Gestión',
    loadComponent: () => import('./invitations-page').then((m) => m.InvitationsPage),
  },
  {
    path: 'historial',
    title: 'Auditoría · Nexo Gestión',
    loadComponent: () => import('./audit/audit-page').then((m) => m.AuditPage),
  },
  {
    path: 'correos',
    title: 'Correos y mensajes · Nexo Gestión',
    loadComponent: () => import('./emails/emails-page').then((m) => m.EmailsPage),
    canDeactivate: [confirmUnsavedChanges({ title: '¿Salir sin guardar?', message: 'Se perderán los cambios de esta plantilla.', tone: 'warning', confirmText: 'Salir sin guardar', cancelText: 'Seguir editando' })],
  },
  {
    matcher: settingsMatcher,
    title: (route) => `${settingsSection(route)?.title ?? 'Configuración'} · Nexo Gestión`,
    canActivate: [(route: ActivatedRouteSnapshot) => !route.paramMap.has('apartado') || !!settingsSection(route) || inject(Router).parseUrl('/plataforma/configuracion')],
    loadComponent: () => import('./settings/settings-page').then((m) => m.PlatformSettingsPage),
    runGuardsAndResolvers: 'pathParamsChange',
    canDeactivate: [confirmUnsavedChanges({ title: '¿Salir sin guardar?', message: 'Se perderán los cambios de este apartado.', tone: 'warning', confirmText: 'Salir sin guardar', cancelText: 'Seguir editando' })],
  },
  {
    path: 'perfil',
    title: 'Mi perfil · Nexo Gestión',
    loadComponent: () => import('../profile/profile-page').then((m) => m.ProfilePage),
  },
];
