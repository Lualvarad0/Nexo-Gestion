import { Routes } from '@angular/router';

export const CALENDAR_ROUTES: Routes = [
  { path: '', title: 'Calendario · Nexo Gestión', loadComponent: () => import('./calendar-page').then((m) => m.CalendarPage) },
];
