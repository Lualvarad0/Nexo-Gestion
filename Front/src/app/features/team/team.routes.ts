import { Routes } from '@angular/router';

export const TEAM_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'resumen' },
  { path: 'resumen', title: 'Resumen del equipo · Nexo Gestión', loadComponent: () => import('./team-pages').then((m) => m.TeamSummaryPage) },
  { path: 'organigrama', title: 'Organigrama · Nexo Gestión', loadComponent: () => import('./team-pages').then((m) => m.OrgChartPage) },
  { path: 'equipos', title: 'Equipos de trabajo · Nexo Gestión', loadComponent: () => import('./team-pages').then((m) => m.TeamsPage) },
  { path: 'usuarios', title: 'Usuarios · Nexo Gestión', loadComponent: () => import('./members-page').then((m) => m.MembersPage) },
  { path: 'roles', title: 'Roles y permisos · Nexo Gestión', loadComponent: () => import('./team-pages').then((m) => m.RolesPage) },
  { path: 'invitaciones', title: 'Invitaciones · Nexo Gestión', loadComponent: () => import('./team-pages').then((m) => m.InvitationsPage) },
];
