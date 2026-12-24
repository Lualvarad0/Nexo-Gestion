import {
  LucideBox,
  LucideTrendingUp,
  LucideTruck,
  LucideBuildingComplex,
  LucideCalendarDays,
  LucideChartColumn,
  LucideCircleCheck,
  LucideClipboardList,
  LucideCircleDollarSign,
  LucideClock,
  LucideRotateCcwClock,
  LucideHouse,
  LucideInbox,
  LucideLayers,
  LucideLayoutDashboard,
  LucideMail,
  LucideMails,
  LucideMapPin,
  LucideReceipt,
  LucideSettings,
  LucideShield,
  LucideShoppingCart,
  LucideSmartphone,
  LucideUsers,
  LucideWrench,
} from '@lucide/angular';
import type { LucideIconData } from '@lucide/angular';
import type { CompanyRole, Module } from '../interfaces/auth';

export interface Section {
  label: string;
  path: string;
  icon: LucideIconData;
  /** Módulo cuyo permiso «Ver» se exige. Por defecto, el del grupo. */
  module?: Module;
  /** Rutas hermanas que también marcan activa esta pestaña (p. ej. las pestañas internas de Inventario). */
  also?: string[];
}

export interface NavModule {
  role?: CompanyRole;
  label: string;
  path: string;
  icon: LucideIconData;
  modules: Module[];
  sections: Section[];
  /** En esta fase el módulo aún no tiene pantallas propias. */
  upcoming?: boolean;
  /** Se oculta a quien ya tiene «Ver» en este módulo (evita duplicar accesos). */
  hideIfCan?: Module;
}

export const COMPANY_NAV: NavModule[] = [
  { label: 'Inicio', path: 'inicio', icon: LucideHouse.icon, modules: ['Home'], sections: [] },
  { label: 'Calendario', path: 'calendario', icon: LucideCalendarDays.icon, modules: ['Calendar'], sections: [] },
  {
    label: 'Herramientas y kits',
    path: 'inventario',
    icon: LucideWrench.icon,
    modules: ['Inventory', 'Tools'],
    sections: [
      { label: 'Repuestos y herramientas', path: 'repuestos', icon: LucideWrench.icon, module: 'Tools', also: ['herramientas', 'mi-kit', 'movimientos'] },
      { label: 'Catálogo de productos', path: 'catalogo', icon: LucideLayers.icon, module: 'Inventory' },
      { label: 'Ubicaciones', path: 'ubicaciones', icon: LucideBuildingComplex.icon, module: 'Inventory' },
    ],
  },
  {
    label: 'Productos y stock',
    path: 'stock',
    icon: LucideBox.icon,
    modules: ['Inventory'],
    sections: [
      { label: 'Resumen de stock', path: 'resumen', icon: LucideChartColumn.icon },
      { label: 'Ingresar mercadería', path: 'ingreso', icon: LucideInbox.icon },
      { label: 'Existencias', path: 'existencias', icon: LucideBox.icon },
      { label: 'Lo que más sale', path: 'salidas', icon: LucideTrendingUp.icon },
      { label: 'Movimientos', path: 'movimientos', icon: LucideRotateCcwClock.icon },
      { label: 'Traslados', path: 'traslados', icon: LucideTruck.icon },
      { label: 'Conteo de inventario', path: 'toma', icon: LucideClipboardList.icon },
    ],
  },
  {
    label: 'Compras y pedidos',
    path: 'compras',
    icon: LucideShoppingCart.icon,
    modules: ['Purchases', 'CustomerOrders'],
    sections: [
      { label: 'Resumen de compras', path: 'resumen', icon: LucideChartColumn.icon, module: 'Purchases' },
      { label: 'Proveedores', path: 'proveedores', icon: LucideBuildingComplex.icon, module: 'Purchases' },
      { label: 'Órdenes de compra', path: 'ordenes', icon: LucideReceipt.icon, module: 'Purchases' },
      { label: 'Recepciones', path: 'recepciones', icon: LucideInbox.icon, module: 'Purchases' },
      { label: 'Pedidos de clientes', path: 'pedidos', icon: LucideClipboardList.icon, module: 'CustomerOrders' },
    ],
  },
  {
    label: 'Ventas',
    path: 'ventas',
    icon: LucideReceipt.icon,
    modules: ['Sales'],
    sections: [
      { label: 'Resumen de ventas', path: 'resumen', icon: LucideChartColumn.icon },
      { label: 'Ventas y facturas', path: 'facturas', icon: LucideReceipt.icon },
      { label: 'Pagos y abonos', path: 'pagos', icon: LucideCircleDollarSign.icon },
      { label: 'Entregas', path: 'entregas', icon: LucideTruck.icon },
    ],
  },
  {
    label: 'Clientes',
    path: 'clientes',
    icon: LucideUsers.icon,
    modules: ['Customers'],
    sections: [
      { label: 'Resumen de clientes', path: 'resumen', icon: LucideChartColumn.icon },
      { label: 'Directorio', path: 'directorio', icon: LucideUsers.icon },
      { label: 'Segmentos', path: 'segmentos', icon: LucideLayers.icon },
      { label: 'Seguimientos', path: 'seguimientos', icon: LucideClipboardList.icon },
    ],
  },
  { label: 'Clientes', path: 'clientes-servicio', icon: LucideUsers.icon, modules: ['Service'], role: 'Technician', sections: [] },
  {
    label: 'Servicio técnico',
    path: 'servicio',
    icon: LucideWrench.icon,
    modules: ['Service'],
    sections: [],
  },
  {
    label: 'Visitas en sitio',
    path: 'visitas',
    icon: LucideMapPin.icon,
    modules: ['Visits'],
    sections: [
      { label: 'Resumen de visitas', path: 'resumen', icon: LucideChartColumn.icon },
      { label: 'Agenda', path: 'agenda', icon: LucideCalendarDays.icon },
      { label: 'Pendientes', path: 'pendientes', icon: LucideClock.icon },
      { label: 'Realizadas', path: 'realizadas', icon: LucideCircleCheck.icon },
      { label: 'Seguimientos', path: 'seguimientos', icon: LucideClipboardList.icon },
      { label: 'Mis visitas', path: 'mi-dia', icon: LucideSmartphone.icon },
    ],
  },
  // Quien no tiene el módulo de visitas (por ejemplo, un técnico) igual ve las que tiene asignadas.
  { label: 'Visitas en sitio', path: 'visitas', icon: LucideMapPin.icon, modules: ['Service'], hideIfCan: 'Visits', sections: [] },
  { label: 'Reportes', path: 'reportes', icon: LucideChartColumn.icon, modules: ['Reports'], sections: [], upcoming: true },
  {
    label: 'Equipo y permisos',
    path: 'equipo',
    icon: LucideShield.icon,
    modules: ['Team'],
    sections: [
      { label: 'Resumen del equipo', path: 'resumen', icon: LucideChartColumn.icon },
      { label: 'Organigrama', path: 'organigrama', icon: LucideLayers.icon },
      { label: 'Equipos de trabajo', path: 'equipos', icon: LucideShield.icon },
      { label: 'Usuarios', path: 'usuarios', icon: LucideUsers.icon },
      { label: 'Roles y permisos', path: 'roles', icon: LucideClipboardList.icon },
      { label: 'Invitaciones', path: 'invitaciones', icon: LucideMail.icon },
    ],
  },
  { label: 'Configuración', path: 'configuracion', icon: LucideSettings.icon, modules: ['Settings'], sections: [] },
];

export interface PlatformNavItem {
  label: string;
  path: string;
  route: string;
  icon: LucideIconData;
  badge?: 'pendingCompanies' | 'expiredInvitations' | 'openSupport';
  badgeTone?: 'amber' | 'red';
}

export const PLATFORM_NAV_GROUPS: { label: string; items: PlatformNavItem[] }[] = [
  {
    label: 'OPERACIÓN',
    items: [
      { label: 'Panel', path: 'panel', route: '/plataforma/panel', icon: LucideLayoutDashboard.icon },
      { label: 'Empresas', path: 'empresas', route: '/plataforma/empresas', icon: LucideBuildingComplex.icon, badge: 'pendingCompanies', badgeTone: 'amber' },
      { label: 'Invitaciones', path: 'invitaciones', route: '/plataforma/invitaciones', icon: LucideMail.icon, badge: 'expiredInvitations', badgeTone: 'red' },
      { label: 'Soporte', path: 'soporte', route: '/admin/soporte', icon: LucideInbox.icon, badge: 'openSupport', badgeTone: 'red' },
    ],
  },
  {
    label: 'SISTEMA',
    items: [
      { label: 'Estado del sistema', path: 'estado', route: '/plataforma/estado', icon: LucideCircleCheck.icon },
      { label: 'Auditoría', path: 'historial', route: '/plataforma/historial', icon: LucideRotateCcwClock.icon },
      { label: 'Correos y mensajes', path: 'correos', route: '/plataforma/correos', icon: LucideMails.icon },
      { label: 'Usuarios', path: 'usuarios', route: '/plataforma/usuarios', icon: LucideUsers.icon },
    ],
  },
  {
    label: 'COMERCIAL',
    items: [
      { label: 'Planes y límites', path: 'planes', route: '/plataforma/planes', icon: LucideCircleDollarSign.icon },
      { label: 'Facturación', path: 'facturacion', route: '/plataforma/facturacion', icon: LucideReceipt.icon },
    ],
  },
];

/** Lista plana conservada para componentes de acceso rápido. */
export const PLATFORM_NAV = PLATFORM_NAV_GROUPS.flatMap((group) => group.items);
