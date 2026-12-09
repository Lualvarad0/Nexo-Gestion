import { Routes } from '@angular/router';
import { VisitListPage } from './visit-table';

export const VISIT_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'resumen' },
  { path: 'resumen', title: 'Resumen de visitas · Nexo Gestión', loadComponent: () => import('./visits-summary-page').then((m) => m.VisitsSummaryPage) },
  { path: 'agenda', title: 'Agenda de visitas · Nexo Gestión', loadComponent: () => import('./agenda-page').then((m) => m.AgendaPage) },
  {
    path: 'pendientes',
    title: 'Visitas pendientes · Nexo Gestión',
    component: VisitListPage,
    data: { title: 'Visitas pendientes', subtitle: 'Dentro y fuera de la ciudad principal', query: { openOnly: true } },
  },
  {
    path: 'realizadas',
    title: 'Visitas realizadas · Nexo Gestión',
    component: VisitListPage,
    data: { title: 'Visitas realizadas', subtitle: 'Con resultado, observaciones y próxima acción', query: {}, statuses: ['Done', 'Cancelled'] },
  },
  {
    path: 'seguimientos',
    title: 'Seguimientos de visitas · Nexo Gestión',
    component: VisitListPage,
    data: { title: 'Seguimientos de visitas', subtitle: 'Próximas acciones registradas al cerrar visitas', query: { withNextAction: true } },
  },
  { path: 'mi-dia', title: 'Mis visitas · Nexo Gestión', loadComponent: () => import('./my-visits-page').then((m) => m.MyVisitsPage) },
];
