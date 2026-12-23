import { Routes } from '@angular/router';

export const CUSTOMER_ROUTES: Routes = [
  ...['nuevo', ':id/editar'].map(path=>({
    path, title: path==='nuevo'?'Nuevo cliente · Nexo Gestión':'Editar cliente · Nexo Gestión',
    canDeactivate:[(page: import('./customer-editor').CustomerEditor)=>page.leave()],
    loadComponent:()=>import('./customer-editor').then(m=>m.CustomerEditor)
  })),
  { path: '', pathMatch: 'full', redirectTo: 'resumen' },
  { path: 'resumen', title: 'Resumen de clientes · Nexo Gestión', loadComponent: () => import('./customers-summary-page').then((m) => m.CustomersSummaryPage) },
  { path: 'directorio', title: 'Directorio de clientes · Nexo Gestión', loadComponent: () => import('./directory-page').then((m) => m.DirectoryPage) },
  { path: 'directorio/:id', title: 'Ficha de cliente · Nexo Gestión', loadComponent: () => import('./customer-detail-page').then((m) => m.CustomerDetailPage) },
  { path: 'segmentos', title: 'Segmentos · Nexo Gestión', loadComponent: () => import('./segments-page').then((m) => m.SegmentsPage) },
  { path: 'seguimientos', title: 'Seguimientos · Nexo Gestión', loadComponent: () => import('./follow-ups-page').then((m) => m.FollowUpsPage) },
];
