import { Routes } from '@angular/router';
import { actionGuard, anonymousGuard, authGuard, companyOwnerGuard, notFoundReturnGuard, ownerHomeGuard, permissionGuard, platformCanMatchGuard, platformGuard, serviceCustomersGuard, settingsMatch, technicalSettingsGuard, upcomingReturnGuard, workspaceGuard } from './core/auth/guards';
import { confirmUnsavedChanges } from './shared/unsaved-changes.guard';

const configSections: Routes = ['empresa','servicio-tecnico','documentos','mensajes','recordatorios','ventas','plan'].map(section => ({
  path: 'configuracion/' + section, pathMatch: 'full', canMatch: [settingsMatch], data: { section },
  title: 'Configuración de la empresa · Nexo Gestión',
  canDeactivate: [confirmUnsavedChanges({title:'¿Salir sin guardar?', message:'Se perderán los cambios en esta sección.', tone:'warning', confirmText:'Salir sin guardar'})],
  loadComponent: () => import('./features/settings/company-config').then(m => m.CompanyConfig),
}));

const confirmProfileExit = confirmUnsavedChanges({
  title: '¿Salir de Mi perfil?',
  message: 'Los cambios que todavía estás editando se perderán.',
  tone: 'warning',
  confirmText: 'Salir sin guardar',
  cancelText: 'Seguir editando',
});

export const routes: Routes = [
  { path: 'seguimiento/:numero', loadComponent: () => import('./features/service/public-quote').then(m => m.PublicQuote) },
  { path: 'presupuesto', loadComponent: () => import('./features/service/public-quote').then(m => m.PublicQuote) },
  { path: 'servicio-tecnico/:id', redirectTo: 'app/servicio/ordenes/:id' },
  { path: '', pathMatch: 'full', redirectTo: 'app' },
  {
    path: 'conteo-asignado',
    title: 'Conteo asignado · Nexo Gestión',
    canActivate: [authGuard],
    data: { focused: true },
    loadComponent: () => import('./features/stock/counts-page').then(m => m.CountsPage),
  },
  {
    path: 'ingresar',
    title: 'Ingresar · Nexo Gestión',
    canActivate: [anonymousGuard],
    loadComponent: () => import('./features/auth/login-page').then((m) => m.LoginPage),
  },
  // Enlaces enviados antes de cambiar la dirección.
  { path: 'invitacion/:token', redirectTo: 'activar/:token' },
  {
    path: 'activar/:token',
    title: 'Activa tu cuenta · Nexo Gestión',
    loadComponent: () => import('./features/activation/activation-page').then((m) => m.ActivationPage),
  },
  {
    path: 'bienvenida',
    canActivate: [authGuard, workspaceGuard],
    children: [
      {
        path: 'empresa',
        title: 'Tu empresa · Nexo Gestión',
        canActivate: [companyOwnerGuard],
        loadComponent: () => import('./features/activation/company-step').then((m) => m.CompanyStep),
      },
      {
        path: 'avisos',
        title: 'Tus avisos · Nexo Gestión',
        loadComponent: () => import('./features/activation/alerts-step').then((m) => m.AlertsStep),
      },
      { path: '**', redirectTo: '/app' },
    ],
  },
  {
    path: 'confirmar-correo/:token',
    title: 'Confirma tu correo · Nexo Gestión',
    loadComponent: () => import('./features/alerts/confirm-email-page').then((m) => m.ConfirmEmailPage),
  },
  {
    path: 'terminos',
    title: 'Términos de uso · Nexo Gestión',
    data: { document: 'terms' },
    loadComponent: () => import('./features/legal/legal-page').then((m) => m.LegalPage),
  },
  {
    path: 'privacidad',
    title: 'Política de privacidad · Nexo Gestión',
    data: { document: 'privacy' },
    loadComponent: () => import('./features/legal/legal-page').then((m) => m.LegalPage),
  },
  {
    path: 'espacios',
    title: 'Elige tu espacio · Nexo Gestión',
    canActivate: [authGuard],
    loadComponent: () => import('./features/auth/workspace-picker').then((m) => m.WorkspacePicker),
  },
  {
    path: 'plataforma',
    canMatch: [platformCanMatchGuard],
    canActivate: [authGuard, platformGuard],
    canActivateChild: [authGuard, platformGuard],
    loadComponent: () => import('./layout/platform/shell/platform-shell').then((m) => m.PlatformShell),
    loadChildren: () => import('./features/platform/platform.routes').then((m) => m.PLATFORM_ROUTES),
  },
  {
    path: 'admin',
    canMatch: [platformCanMatchGuard],
    canActivate: [authGuard, platformGuard],
    canActivateChild: [authGuard, platformGuard],
    loadComponent: () => import('./layout/platform/shell/platform-shell').then((m) => m.PlatformShell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'soporte' },
      {
        path: 'soporte',
        title: 'Bandeja de soporte · Nexo Gestión',
        data: { admin: true },
        loadComponent: () => import('./features/support/support-page').then((m) => m.SupportPage),
      },
      {
        path: 'soporte/:id',
        title: 'Conversación de soporte · Nexo Gestión',
        data: { admin: true },
        loadComponent: () => import('./features/support/support-page').then((m) => m.SupportPage),
      },
    ],
  },
  {
    path: 'app',
    canActivate: [authGuard, workspaceGuard],
    canActivateChild: [authGuard, workspaceGuard],
    loadComponent: () => import('./layout/company/shell/company-shell').then((m) => m.CompanyShell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'inicio' },
      {
        path: 'soporte',
        title: 'Mis tickets · Nexo Gestión',
        loadComponent: () => import('./features/support/support-page').then((m) => m.SupportPage),
      },
      {
        path: 'soporte/:id',
        title: 'Conversación de soporte · Nexo Gestión',
        loadComponent: () => import('./features/support/support-page').then((m) => m.SupportPage),
      },
      {
        path: 'inicio',
        title: 'Inicio · Nexo Gestión',
        canMatch: [ownerHomeGuard],
        canActivate: [permissionGuard('Home')],
        loadComponent: () => import('./features/home/owner-home-page').then((m) => m.InicioPropietarioComponent),
      },
      {
        path: 'inicio',
        title: 'Inicio · Nexo Gestión',
        canActivate: [permissionGuard('Home')],
        loadComponent: () => import('./features/home/home-page').then((m) => m.HomePage),
      },
      {
        path: 'inicio/arqueo',
        title: 'Arqueo de caja · Nexo Gestión',
        canMatch: [ownerHomeGuard],
        canActivate: [permissionGuard('Sales')],
        data: { cashRegister: true },
        loadComponent: () => import('./features/home/owner-cash').then(m => m.OwnerCashPanel),
      },
      {
        path: 'inicio/por-cobrar',
        title: 'Por cobrar · Nexo Gestión',
        canMatch: [ownerHomeGuard],
        canActivate: [permissionGuard('Home')],
        data: { receivables: true },
        loadComponent: () => import('./features/home/owner-home-page').then((m) => m.InicioPropietarioComponent),
      },
      {
        path: 'inventario',
        canActivate: [permissionGuard('Inventory', 'Tools')],
        loadChildren: () => import('./features/inventory/inventory.routes').then((m) => m.INVENTORY_ROUTES),
      },
      {
        path: 'stock',
        canActivate: [permissionGuard('Inventory')],
        loadChildren: () => import('./features/stock/stock.routes').then((m) => m.STOCK_ROUTES),
      },
      {
        path: 'compras',
        canActivate: [permissionGuard('Purchases', 'CustomerOrders')],
        loadChildren: () => import('./features/purchasing/purchasing.routes').then((m) => m.PURCHASING_ROUTES),
      },
      {
        path: 'ventas',
        canActivate: [permissionGuard('Sales')],
        loadChildren: () => import('./features/sales/sales.routes').then((m) => m.SALES_ROUTES),
      },
      {
        path: 'calendario',
        canActivate: [permissionGuard('Calendar')],
        loadChildren: () => import('./features/calendar/calendar.routes').then((m) => m.CALENDAR_ROUTES),
      },
      { path: 'visitas/mi-dia', pathMatch: 'full', redirectTo: 'visitas' },
      {
        path: 'visitas',
        pathMatch: 'full',
        title: 'Visitas en sitio · Nexo Gestión',
        canActivate: [permissionGuard('Visits', 'Service')],
        loadComponent: () => import('./features/visits/field-visits-page').then(m => m.FieldVisitsPage),
      },
      {
        path: 'visitas',
        canActivate: [permissionGuard('Visits')],
        loadChildren: () => import('./features/visits/visits.routes').then((m) => m.VISIT_ROUTES),
      },
      {
        path: 'mis-visitas',
        pathMatch: 'full',
        redirectTo: 'visitas',
      },
      {
        path: 'clientes-servicio',
        canActivate: [serviceCustomersGuard],
        children: [
          { path: '', title: 'Clientes de servicio técnico · Nexo Gestión', loadComponent: () => import('./features/customers/service-customer-pages').then(m => m.ServiceCustomersPage) },
          { path: ':id', title: 'Historial del cliente · Nexo Gestión', loadComponent: () => import('./features/customers/service-customer-pages').then(m => m.ServiceCustomerPage) },
        ],
      },
      {
        path: 'clientes',
        canActivate: [permissionGuard('Customers')],
        loadChildren: () => import('./features/customers/customers.routes').then((m) => m.CUSTOMER_ROUTES),
      },
      {
        path: 'servicio',
        canActivate: [permissionGuard('Service')],
        loadChildren: () => import('./features/service/service.routes').then((m) => m.SERVICE_ROUTES),
      },
      {
        path: 'equipo',
        canActivate: [permissionGuard('Team')],
        loadChildren: () => import('./features/team/team.routes').then((m) => m.TEAM_ROUTES),
      },
      {
        path: 'configuracion/tecnica',
        pathMatch: 'full',
        redirectTo: 'configuracion/servicio-tecnico',
      },
      ...configSections,
      { path: 'configuracion', pathMatch: 'full', redirectTo: 'configuracion/empresa' },
      {
        path: 'configuracion/servicio-tecnico/:seccion', canMatch: [settingsMatch],
        title: 'Configuración técnica · Nexo Gestión',
        canActivate: [technicalSettingsGuard],
        data: { technical: true },
        loadComponent: () => import('./features/settings/settings-page').then(m => m.SettingsPage),
      },
      {
        path: 'configuracion/avanzada', canMatch: [settingsMatch],
        title: 'Configuración · Nexo Gestión',
        canActivate: [technicalSettingsGuard],
        data: { technical: false },
        loadComponent: () => import('./features/settings/settings-page').then((m) => m.SettingsPage),
      },
      {
        path: 'perfil',
        pathMatch: 'full',
        redirectTo: 'perfil/datos',
      },
      {
        path: 'perfil/:seccion',
        title: 'Mi perfil · Nexo Gestión',
        canDeactivate: [(page, route, current, next) =>
          /^\/app\/perfil(?:\/|[?#]|$)/.test(next.url) || confirmProfileExit(page, route, current, next)],
        loadComponent: () => import('./features/profile/profile-page').then((m) => m.ProfilePage),
      },
      {
        path: 'sin-acceso',
        title: 'Sin acceso · Nexo Gestión',
        loadComponent: () => import('./features/shared/pages').then((m) => m.NoAccessView),
      },
      {
        path: 'servicio-tecnico',
        pathMatch: 'full',
        title: 'Servicio técnico · Nexo Gestión',
        canActivate: [permissionGuard('Service')],
        loadComponent: () => import('./features/service/orders-page').then(m => m.OrdersPage),
      },
      {
        path: 'servicio-tecnico/historial-serie',
        title: 'Historial por serie · Nexo Gestión',
        canActivate: [permissionGuard('Service')],
        loadComponent: () => import('./features/service/serial-history-page').then(m => m.SerialHistoryPage),
      },
      {
        path: 'servicio-tecnico/recepcion',
        title: 'Recepción de equipos · Nexo Gestión',
        canActivate: [permissionGuard('Service')],
        loadChildren: () => import('./features/service/reception-route').then(m => m.RECEPTION_ROUTES),
      },
      {
        path: 'servicio-tecnico/en-sitio',
        canDeactivate: [(page: { canLeave(): boolean | Promise<boolean> }) => page.canLeave()],
        title: 'Servicio en sitio · Nexo Gestión',
        canActivate: [actionGuard('Service', 'Create')],
        loadComponent: () => import('./features/service/on-site-page').then(m => m.OnSitePage),
      },
      {
        path: 'servicio-tecnico/:id', redirectTo: 'servicio/ordenes/:id',
      },
      {
        path: ':module',
        canActivate: [upcomingReturnGuard],
        loadComponent: () => import('./features/shared/pages').then((m) => m.UpcomingPage),
      },
    ],
  },
  { path: '**', canActivate: [notFoundReturnGuard], loadComponent: () => import('./features/shared/pages').then((m) => m.NotFoundPage) },
];
