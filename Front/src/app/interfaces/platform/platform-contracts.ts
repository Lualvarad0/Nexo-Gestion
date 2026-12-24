import type { CompanyRole } from '../auth';

export type CompanyStatus = 'Pending' | 'Active' | 'Suspended' | 'Archived';
export type BusinessActivity = 'MobileRepair' | 'ComputerRepair' | 'ElectronicsRetail' | 'FieldServices' | 'Other' | 'TechnicalService';
export const BUSINESS_ACTIVITIES: Record<BusinessActivity, string> = {
  TechnicalService: 'Servicio técnico',
  MobileRepair: 'Reparación de celulares',
  ComputerRepair: 'Soporte informático',
  ElectronicsRetail: 'Venta de electrónica',
  FieldServices: 'Servicios en sitio',
  Other: 'Otra actividad',
};

/** Clave de un plan: Basic, Professional, Enterprise o la de uno nuevo. Su nombre viene del servidor. */
export type CompanyPlan = string;

export type PlanModule = 'Sales' | 'Service' | 'Inventory' | 'Tools' | 'Visits' | 'WhatsApp' | 'Reminders' | 'BranchPermissions' | 'FullExport';

/** Un límite nulo significa «sin límite». Precios en dólares, sin IVA. */
export interface PlatformPlan {
  key: CompanyPlan;
  name: string;
  tagline: string;
  color: string;
  monthlyPrice: number;
  yearlyPrice: number;
  maxUsers: number | null;
  maxBranches: number | null;
  storageGb: number | null;
  ordersPerMonth: number | null;
  supportHours: number;
  modules: { key: PlanModule; label: string; included: boolean }[];
  nextMonthlyPrice: number | null;
  nextYearlyPrice: number | null;
  nextPriceAt: string | null;
}

export type PlanPayment = 'Courtesy' | 'Trial' | 'Paid';
export type PlanEnd = 'NotifyMe' | 'MoveToBasic' | 'MoveToPaid';

/** Cómo tiene su plan la empresa. `until` es el último día incluido; nulo, sin fecha. */
export interface CompanySubscription {
  payment: PlanPayment;
  since: string;
  until: string | null;
  atEnd: PlanEnd | null;
  reason: string;
  assignedAt: string;
}

/** Cupo de usuarios: al límite, en gracia o con la gracia terminada (ya no puede invitar). */
export type LimitState = 'Ok' | 'AtLimit' | 'Grace' | 'GraceEnded';

export interface BillingState {
  active: boolean;
  changedAt: string | null;
  collected: number;
  /** Lo que entraría al mes con los planes pagados, sin cortesías ni pruebas. */
  expected: number;
  payingCompanies: number;
  graceUsers: number;
  graceDays: number;
}

export interface AssignPlan {
  plan: CompanyPlan;
  payment: PlanPayment;
  until: string | null;
  atEnd: PlanEnd | null;
  reason: string;
}

export interface SavePlan extends Pick<PlatformPlan, 'name' | 'tagline' | 'color' | 'monthlyPrice' | 'yearlyPrice' | 'maxUsers' | 'maxBranches' | 'storageGb' | 'ordersPerMonth' | 'supportHours'> {
  modules: PlanModule[];
}

export interface PlanHistoryItem {
  at: string;
  by: string;
  description: string;
  reason: string | null;
  changes: { field: string; before: string | null; after: string | null }[];
}

export type InventoryMode = 'OwnLocations' | 'ThirdPartyWarehouse' | 'Mixed';

export type OwnerInvitationState = 'NotSent' | 'Pending' | 'Accepted' | 'Expired' | 'Revoked';

export type AuditCategory =
  'Administrative' | 'SupportAccess' | 'Suspension' | 'Reactivation' | 'DataChange' | 'Security' | 'System';

export interface CompanyItem {
  id: string;
  name: string;
  legalName: string;
  slug: string;
  country: string;
  plan: CompanyPlan | null;
  planName: string | null;
  subscription: CompanySubscription | null;
  limitState: LimitState;
  graceEndsAt: string | null;
  ownUserLimit: number | null;
  status: CompanyStatus;
  statusReason: string | null;
  ownerName: string;
  ownerEmail: string;
  createdAt: string;
  users: number;
  userLimit: number | null;
  pendingInvitations: number;
  activity?: BusinessActivity | null;
  planAssignedAt?: string | null;
  city?: string | null;
  lastActivity?: string | null;
  isTest?: boolean;
  invitation: OwnerInvitationState;
  invitationSentAt: string | null;
  invitationExpiresAt: string | null;
  taxId?: string | null;
  logoBackground?: string | null;
  logoInitials?: string | null;
  orders30Days?: number;
  orders14Days?: number[];
  activationStep?: number;
  invitationExpired?: boolean;
  atencion?: string | null;
  invitationUrl?: string | null;
  inventoryMode: InventoryMode;
}

export interface CompanyDirectoryPage {
  items: CompanyItem[];
  total: number;
  page: number;
  size: number;
  statusCounts: Partial<Record<CompanyStatus, number>>;
  hiddenTestCount?: number;
}

export interface CompanyInviter {
  inviterId: string | null;
  inviterName: string;
  peopleCount: number;
  invitations: {
    id: string;
    fullName: string;
    email: string;
    kind: 'Owner' | 'Member';
    role: string;
    sentAt: string;
    acceptedAt: string | null;
    status: Exclude<OwnerInvitationState, 'NotSent'>;
  }[];
}

export interface AuditEntry {
  id: string;
  at: string;
  userName: string;
  action: string;
  description: string;
  category: AuditCategory;
  companyId: string | null;
  companySlug: string | null;
  companyName?: string | null;
}

export interface PlatformDashboard {
  active: number;
  pending: number;
  suspended: number;
  users: number;
  createdPerMonth: { year: number; month: number; count: number; realCount: number; testCount: number }[];
  recentActions: AuditEntry[];
  expiredInvitations: CompanyItem[];
}

export interface EmailCheck {
  email: string;
  valid: boolean;
  status: 'Valid' | 'Malformed' | 'DomainNotFound' | 'NoMailServer' | 'Unverifiable';
  message: string | null;
}

export interface CreateCompany {
  activity?: BusinessActivity | null;
  name: string;
  legalName: string;
  contactName: string;
  contactEmail: string;
  country: string;
  inventoryMode: InventoryMode;
  operatorName: string | null;
  operatorTaxId: string | null;
  operatorContact: string | null;
  slug: string;
  plan: CompanyPlan | null;
  payment: PlanPayment;
  planReason: string | null;
}

export interface SlugAvailability {
  slug: string;
  available: boolean;
  suggestion: string;
}

export interface UpdateCompany {
  activity?: BusinessActivity | null;
  name: string;
  legalName: string;
  contactEmail: string;
  country: string;
}

export interface SendOwnerInvitation {
  copyOnly?: boolean;
  pendingOnly?: boolean;
  reason?: string;
  fullName: string;
  email: string;
  role: CompanyRole;
  message: string | null;
}
