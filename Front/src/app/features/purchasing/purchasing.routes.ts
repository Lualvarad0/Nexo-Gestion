import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';
import { AuthStore } from '../../core/auth/auth-store';
import { permissionGuard } from '../../core/auth/guards';
import { NoAccessView } from '../shared/pages';

export const PURCHASING_ROUTES: Routes = [
  {
    path: '',
    pathMatch: 'full',
    // Quien solo maneja pedidos de clientes entra directo a Pedidos (guarda: corre tras recuperar la sesión).
    canActivate: [() => inject(Router).createUrlTree(['/app/compras', inject(AuthStore).can('Purchases') ? 'resumen' : 'pedidos'])],
    component: NoAccessView,
  },
  { path: 'resumen', title: 'Resumen de compras · Nexo Gestión', canActivate: [permissionGuard('Purchases')], loadComponent: () => import('./purchasing-summary-page').then((m) => m.PurchasingSummaryPage) },
  { path: 'proveedores', title: 'Proveedores · Nexo Gestión', canActivate: [permissionGuard('Purchases')], loadComponent: () => import('./suppliers-page').then((m) => m.SuppliersPage) },
  { path: 'ordenes', title: 'Órdenes de compra · Nexo Gestión', canActivate: [permissionGuard('Purchases')], loadComponent: () => import('./purchase-orders-page').then((m) => m.PurchaseOrdersPage) },
  { path: 'recepciones', title: 'Recepciones · Nexo Gestión', canActivate: [permissionGuard('Purchases')], loadComponent: () => import('./receptions-page').then((m) => m.ReceptionsPage) },
  { path: 'pedidos', title: 'Pedidos de clientes · Nexo Gestión', canActivate: [permissionGuard('CustomerOrders')], loadComponent: () => import('./customer-orders-page').then((m) => m.CustomerOrdersPage) },
];
