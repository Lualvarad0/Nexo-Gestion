import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/auth/guards';

export const INVENTORY_ROUTES: Routes = [
  // Catálogo de productos de venta y ubicaciones (sin cambios).
  {
    path: 'catalogo',
    title: 'Catálogo de productos · Nexo Gestión',
    canActivate: [permissionGuard('Inventory')],
    loadComponent: () => import('./catalog-page').then((m) => m.CatalogPage),
  },
  {
    path: 'catalogo/:id',
    title: 'Ficha de producto · Nexo Gestión',
    canActivate: [permissionGuard('Inventory')],
    loadComponent: () => import('./product-detail-page').then((m) => m.ProductDetailPage),
  },
  {
    path: 'ubicaciones',
    title: 'Ubicaciones · Nexo Gestión',
    canActivate: [permissionGuard('Inventory')],
    loadComponent: () => import('./locations-page').then((m) => m.LocationsPage),
  },
  // Inventario de taller: repuestos, insumos y herramientas, con las pestañas en la URL.
  {
    path: '',
    loadComponent: () => import('./workshop/inventory-shell').then((m) => m.InventoryShell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'repuestos' },
      {
        path: 'repuestos',
        title: 'Inventario · Nexo Gestión',
        loadComponent: () => import('./workshop/parts-tab').then((m) => m.PartsTab),
      },
      {
        path: 'herramientas',
        title: 'Herramientas · Inventario · Nexo Gestión',
        loadComponent: () => import('./workshop/tools-tab').then((m) => m.ToolsTab),
      },
      {
        path: 'mi-kit',
        title: 'Mi kit · Inventario · Nexo Gestión',
        loadComponent: () => import('./workshop/kit-tab').then((m) => m.KitTab),
      },
      {
        path: 'movimientos',
        title: 'Movimientos · Inventario · Nexo Gestión',
        loadComponent: () => import('./workshop/movements-tab').then((m) => m.MovementsTab),
      },
    ],
  },
];
