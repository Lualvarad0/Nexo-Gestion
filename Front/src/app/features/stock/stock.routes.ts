import { Routes } from '@angular/router';

export const STOCK_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'resumen' },
  { path: 'resumen', title: 'Resumen de stock · Nexo Gestión', loadComponent: () => import('./stock-summary-page').then((m) => m.StockSummaryPage) },
  { path: 'ingreso', title: 'Ingresar mercadería · Nexo Gestión', loadComponent: () => import('./stock-entry-page').then((m) => m.StockEntryPage) },
  { path: 'existencias', title: 'Existencias · Nexo Gestión', loadComponent: () => import('./stock-list-page').then((m) => m.StockListPage) },
  { path: 'salidas', title: 'Lo que más sale · Nexo Gestión', loadComponent: () => import('./outflows-page').then((m) => m.OutflowsPage) },
  { path: 'movimientos', title: 'Movimientos · Nexo Gestión', loadComponent: () => import('./movements-page').then((m) => m.MovementsPage) },
  { path: 'traslados', title: 'Traslados · Nexo Gestión', loadComponent: () => import('./movements-page').then((m) => m.MovementsPage), data: { transfers: true } },
  { path: 'toma', title: 'Toma física · Nexo Gestión', loadComponent: () => import('./counts-page').then((m) => m.CountsPage) },
];
