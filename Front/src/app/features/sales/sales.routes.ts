import { Routes } from '@angular/router';
import { actionGuard } from '../../core/auth/guards';

export const SALES_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'resumen' },
  { path: 'resumen', title: 'Resumen de ventas · Nexo Gestión', loadComponent: () => import('./sales-summary-page').then((m) => m.SalesSummaryPage) },
  { path: 'facturas', title: 'Ventas y facturas · Nexo Gestión', loadComponent: () => import('./sales-list-page').then((m) => m.SalesListPage) },
  {
    path: 'nueva',
    title: 'Registrar venta · Nexo Gestión',
    canActivate: [actionGuard('Sales', 'Create')],
    loadComponent: () => import('./new-sale-page').then((m) => m.NewSalePage),
  },
  { path: 'pagos', title: 'Pagos y abonos · Nexo Gestión', loadComponent: () => import('./collections-page').then((m) => m.CollectionsPage) },
  { path: 'entregas', title: 'Entregas · Nexo Gestión', loadComponent: () => import('./pickups-page').then((m) => m.PickupsPage) },
];
