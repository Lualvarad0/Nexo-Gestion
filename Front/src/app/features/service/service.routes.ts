import { receptionGuard } from './reception-route';
import { Routes } from '@angular/router';

export const SERVICE_ROUTES: Routes = [
  // El resumen del técnico está en Inicio: el módulo abre directo en todas las órdenes.
  { path: '', pathMatch: 'full', redirectTo: '/app/servicio-tecnico' },
  { path: 'panel', redirectTo: '/app/servicio-tecnico' },
  { path: 'recepcion', canDeactivate: [receptionGuard], title: 'Recepción de equipos · Nexo Gestión', loadComponent: () => import('./reception-page').then((m) => m.ReceptionPage) },
  { path: 'ordenes', title: 'Todas las órdenes · Nexo Gestión', loadComponent: () => import('./orders-page').then((m) => m.OrdersPage) },
  { path: 'en-proceso', title: 'En proceso · Nexo Gestión', loadComponent: () => import('./orders-page').then((m) => m.OrdersPage) },
  { path: 'listos', title: 'Listos para entrega · Nexo Gestión', loadComponent: () => import('./orders-page').then((m) => m.OrdersPage), data: { estado: 'ReadyForDelivery' } },
  { path: 'entregas', title: 'Entregas realizadas · Nexo Gestión', loadComponent: () => import('./orders-page').then((m) => m.OrdersPage), data: { estado: 'Delivered' } },
  { path: 'historial', title: 'Historial por serie · Nexo Gestión', loadComponent: () => import('./serial-history-page').then((m) => m.SerialHistoryPage) },
  { path: 'ordenes/:id', title: 'Orden de trabajo · Nexo Gestión', loadComponent: () => import('./order-detail-page').then((m) => m.OrderDetailPage) },
];
