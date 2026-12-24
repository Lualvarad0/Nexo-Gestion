import type { VisitStatus } from '../interfaces/visits';
import type { SaleDeliveryKey, SalePaymentStatus } from '../interfaces/sales';
import type { OrderStatus, PurchaseStatus } from '../interfaces/purchasing';
import { LucideIconData } from '@lucide/angular';
import type { AuditCategory, CompanyPlan, CompanyStatus, InventoryMode, OwnerInvitationState } from '../interfaces/platform';
import type { DeliveryPayment, ServiceStatus } from '../interfaces/service';
import type { ToolStatus } from '../interfaces/inventory';
import { ICONS } from './icons';
import type { StockStatusKey, MovementTypeKey, CountStatusKey, LocationTypeKey } from '../interfaces/stock';
import type { PersonTypeKey, CompanySizeKey, SegmentKey, FollowUpStatusKey } from '../interfaces/customers';

export type Tone = 'ok' | 'warn' | 'err' | 'info' | 'brand' | 'neutral';

/** Un estado siempre se muestra con texto, ícono y color. */
export interface StatusLook {
  label: string;
  tone: Tone;
  icon: LucideIconData;
}

export const SERVICE_FLOW: ServiceStatus[] = ['Received', 'Diagnosing', 'PendingApproval', 'Repairing', 'ReadyForDelivery', 'Delivered'];

export const SERVICE_STATUS: Record<ServiceStatus, StatusLook> = {
  Received: { label: 'Recibido', tone: 'neutral', icon: ICONS.inbox },
  Diagnosing: { label: 'En diagnóstico', tone: 'info', icon: ICONS.search },
  PendingApproval: { label: 'Pendiente de aprobación', tone: 'warn', icon: ICONS.waiting },
  Repairing: { label: 'En reparación', tone: 'brand', icon: ICONS.wrench },
  ReadyForDelivery: { label: 'Listo para entregar', tone: 'ok', icon: ICONS.package },
  Delivered: { label: 'Entregado', tone: 'ok', icon: ICONS.ok },
};

/** Texto del botón que lleva al siguiente estado (prototipo). */
export const NEXT_STEP_LABEL: Partial<Record<ServiceStatus, string>> = {
  Diagnosing: 'Iniciar diagnóstico',
  PendingApproval: 'Enviar presupuesto a aprobación',
  Repairing: 'Cliente aprobó: iniciar reparación',
  ReadyForDelivery: 'Marcar listo para entregar',
};

export const PAYMENT_LABEL: Record<DeliveryPayment, string> = {
  PaidAtCashier: 'Pagado en caja',
  SupervisorAuthorized: 'Autorizado por supervisor (crédito)',
  Warranty: 'Cubierto por garantía',
};

export const COMPANY_STATUS: Record<CompanyStatus, StatusLook> = {
  Active: { label: 'Activo', tone: 'ok', icon: ICONS.ok },
  Pending: { label: 'Pendiente', tone: 'warn', icon: ICONS.clock },
  Suspended: { label: 'Suspendido', tone: 'err', icon: ICONS.ban },
  Archived: { label: 'Archivado', tone: 'neutral', icon: ICONS.lock },
};

export const INVITATION_STATE: Record<OwnerInvitationState, StatusLook> = {
  NotSent: { label: 'Sin enviar', tone: 'neutral', icon: ICONS.mail },
  Pending: { label: 'Pendiente', tone: 'warn', icon: ICONS.clock },
  Accepted: { label: 'Aceptada', tone: 'ok', icon: ICONS.ok },
  Expired: { label: 'Vencida', tone: 'err', icon: ICONS.warning },
  Revoked: { label: 'Revocada', tone: 'neutral', icon: ICONS.closed },
};

export const TOOL_STATUS: Record<ToolStatus, StatusLook> = {
  Available: { label: 'Disponible', tone: 'ok', icon: ICONS.ok },
  Assigned: { label: 'Asignada', tone: 'brand', icon: ICONS.user },
  InField: { label: 'En campo', tone: 'info', icon: ICONS.truck },
  Maintenance: { label: 'En mantenimiento', tone: 'warn', icon: ICONS.wrench },
  Overdue: { label: 'Vencida', tone: 'err', icon: ICONS.warning },
};

export const AUDIT_CATEGORY: Record<AuditCategory, StatusLook> = {
  Administrative: { label: 'Administrativa', tone: 'info', icon: ICONS.file },
  SupportAccess: { label: 'Soporte auditado', tone: 'warn', icon: ICONS.eye },
  Suspension: { label: 'Suspensión', tone: 'err', icon: ICONS.ban },
  Reactivation: { label: 'Reactivación', tone: 'ok', icon: ICONS.refresh },
  DataChange: { label: 'Cambio de datos', tone: 'neutral', icon: ICONS.edit },
  Security: { label: 'Seguridad', tone: 'brand', icon: ICONS.shield },
  System: { label: 'Sistema', tone: 'neutral', icon: ICONS.refresh },
};

export const PLAN_LABEL: Record<CompanyPlan, string> = { Basic: 'Básico', Professional: 'Profesional', Enterprise: 'Empresarial' };

export const INVENTORY_MODE: Record<InventoryMode, string> = {
  OwnLocations: 'La empresa administra bodegas y tiendas propias',
  ThirdPartyWarehouse: 'La empresa utiliza una bodega operada por otra entidad',
  Mixed: 'La empresa combina ubicaciones propias y bodegas operadas por otra entidad',
};

export const COUNTRIES = ['Ecuador', 'Perú', 'Colombia', 'Panamá'];

export const STOCK_STATUS: Record<StockStatusKey, StatusLook> = {
  Available: { label: 'Disponible', tone: 'ok', icon: ICONS.ok },
  Low: { label: 'Stock bajo', tone: 'warn', icon: ICONS.warning },
  Out: { label: 'Agotado', tone: 'err', icon: ICONS.closed },
};

export const MOVEMENT_TYPE: Record<MovementTypeKey, StatusLook> = {
  Entry: { label: 'Entrada', tone: 'ok', icon: ICONS.inbox },
  Exit: { label: 'Salida', tone: 'warn', icon: ICONS.logout },
  Transfer: { label: 'Traslado', tone: 'info', icon: ICONS.truck },
  Sale: { label: 'Venta', tone: 'brand', icon: ICONS.package },
  Adjustment: { label: 'Ajuste', tone: 'neutral', icon: ICONS.edit },
  ServiceUse: { label: 'Repuesto de servicio', tone: 'warn', icon: ICONS.wrench },
  SupplyUse: { label: 'Consumo de insumo', tone: 'warn', icon: ICONS.box },
  Reserve: { label: 'Reservado', tone: 'info', icon: ICONS.lock },
  ReleaseReservation: { label: 'Reserva liberada', tone: 'neutral', icon: ICONS.package },
  Return: { label: 'Devolución', tone: 'ok', icon: ICONS.inbox },
};

export const COUNT_STATUS: Record<CountStatusKey, StatusLook> = {
  Scheduled: { label: 'Programado', tone: 'info', icon: ICONS.calendar },
  Cancelled: { label: 'Cancelado', tone: 'neutral', icon: ICONS.close },
  Counting: { label: 'En conteo', tone: 'info', icon: ICONS.clipboard },
  InReview: { label: 'En revisión', tone: 'warn', icon: ICONS.waiting },
  Approved: { label: 'Aprobado', tone: 'ok', icon: ICONS.ok },
};

export const LOCATION_TYPE: Record<LocationTypeKey, string> = {
  Warehouse: 'Bodega',
  Store: 'Tienda',
  Premises: 'Local',
  Other: 'Otra ubicación',
};

export const PERSON_TYPE: Record<PersonTypeKey, string> = { Natural: 'Persona natural', Legal: 'Persona jurídica' };
export const COMPANY_SIZE: Record<CompanySizeKey, string> = { None: 'No aplica', Micro: 'Micro', Small: 'Pequeña', Medium: 'Mediana', Large: 'Grande' };

export const SEGMENT: Record<SegmentKey, StatusLook> = {
  Regular: { label: 'Habitual', tone: 'ok', icon: ICONS.ok },
  New: { label: 'Nuevo', tone: 'brand', icon: ICONS.plus },
  Inactive: { label: 'Inactivo', tone: 'warn', icon: ICONS.clock },
};

export const FOLLOW_UP_STATUS: Record<FollowUpStatusKey, StatusLook> = {
  Pending: { label: 'Pendiente', tone: 'info', icon: ICONS.clock },
  Overdue: { label: 'Vencido', tone: 'err', icon: ICONS.warning },
  Done: { label: 'Realizada', tone: 'ok', icon: ICONS.ok },
};

export const PURCHASE_STATUS: Record<PurchaseStatus, StatusLook> = {
  Draft: { label: 'Borrador', tone: 'neutral', icon: ICONS.edit },
  Sent: { label: 'Enviada', tone: 'info', icon: ICONS.send },
  PartiallyReceived: { label: 'Recibida parcialmente', tone: 'warn', icon: ICONS.waiting },
  Received: { label: 'Recibida', tone: 'ok', icon: ICONS.ok },
  Cancelled: { label: 'Cancelada', tone: 'neutral', icon: ICONS.closed },
};

export const ORDER_STATUS: Record<OrderStatus, StatusLook> = {
  Confirmed: { label: 'Confirmado', tone: 'info', icon: ICONS.ok },
  ReadyForDispatch: { label: 'Listo para despacho', tone: 'ok', icon: ICONS.truck },
  Delivered: { label: 'Entregado', tone: 'ok', icon: ICONS.package },
  Cancelled: { label: 'Cancelado', tone: 'neutral', icon: ICONS.closed },
  Late: { label: 'Atrasado', tone: 'err', icon: ICONS.warning },
};

export const PAYMENT_TERMS = ['Contado', 'Crédito 15 días', 'Crédito 30 días', 'Crédito 45 días'];
export const PAYMENT_METHODS = ['Efectivo', 'Transferencia', 'Tarjeta', 'Cheque'];

export const ENTRY_ORIGINS = ['Compra directa', 'Devolución de cliente', 'Ajuste positivo'];
export const EXIT_REASONS = ['Consumo interno', 'Garantía a proveedor', 'Merma o daño', 'Repuesto para servicio técnico'];

export const MONTHS = ['Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];
export const MONTHS_SHORT = ['Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic'];

export const SALE_PAYMENT_STATUS: Record<SalePaymentStatus, StatusLook> = {
  Paid: { label: 'Pagado', tone: 'ok', icon: ICONS.ok },
  Pending: { label: 'Saldo pendiente', tone: 'warn', icon: ICONS.clock },
  Overdue: { label: 'Vencido', tone: 'err', icon: ICONS.warning },
};

export const SALE_DELIVERY: Record<SaleDeliveryKey, StatusLook> = {
  Delivered: { label: 'Entregado', tone: 'ok', icon: ICONS.package },
  PendingPickup: { label: 'Pendiente de retiro', tone: 'warn', icon: ICONS.waiting },
};

/** Formas de pago de una venta. «Tarjeta» aplica el precio con tarjeta; «Crédito N días» deja el saldo a N días. */
export const SALE_METHODS = ['Contado', 'Transferencia', 'Tarjeta', 'Crédito 15 días', 'Crédito 30 días'];
export const CONTACT_CHANNELS = ['Llamada', 'WhatsApp', 'Correo', 'En persona'];

export const VISIT_STATUS: Record<VisitStatus, StatusLook> = {
  Pending: { label: 'Pendiente', tone: 'warn', icon: ICONS.clock },
  Started: { label: 'Iniciada', tone: 'info', icon: ICONS.dot },
  Traveling: { label: 'En camino', tone: 'info', icon: ICONS.truck },
  Done: { label: 'Realizada', tone: 'ok', icon: ICONS.ok },
  Rescheduled: { label: 'Reprogramada', tone: 'neutral', icon: ICONS.calendar },
  Cancelled: { label: 'Cancelada', tone: 'err', icon: ICONS.closed },
};
