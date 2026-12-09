import { Routes } from '@angular/router';

const companyPage = () => import('./platform-company-page').then(m => m.PlatformCompanyPage);

export const PLATFORM_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'panel' },
  {
    path: 'panel',
    title: 'Panel de plataforma · Nexo Gestión',
    loadComponent: () => import('./dashboard-page').then((m) => m.PlatformDashboardPage),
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
    title: 'Control del sistema · Nexo Gestión',
    loadComponent: () => import('./system-control-page').then(m => m.SystemControlPage),
  },
  {
    path: 'planes',
    title: 'Planes · Nexo Gestión',
    loadComponent: () => import('./plans-page').then(m => m.PlansPage),
  },
  {
    path: 'contrasenas',
    title: 'Restablecer contraseñas · Nexo Gestión',
    loadComponent: () => import('./password-admin-page').then(m => m.PasswordAdminPage),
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
    title: 'Historial y auditoría · Nexo Gestión',
    loadComponent: () => import('./audit-page').then((m) => m.AuditPage),
  },
  {
    path: 'perfil',
    title: 'Mi perfil · Nexo Gestión',
    loadComponent: () => import('../profile/profile-page').then((m) => m.ProfilePage),
  },
];
