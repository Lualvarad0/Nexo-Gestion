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

export type CompanyPlan = 'Basic' | 'Professional' | 'Enterprise';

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
  plan: CompanyPlan;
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

export interface PlatformSummary {
  activeCompanies: number;
  newCompaniesThisMonth: number;
  companiesUsedThisWeek: number;
  pendingCompanies: number;
  expiredInvitations: number;
  openTickets: number;
  ticketsWithoutResponse24Hours: number;
  activeUsers: number;
  registeredUsers: number;
  ordersCreated: number;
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
  plan: CompanyPlan;
}

export interface SlugAvailability {
  slug: string;
  available: boolean;
  suggestion: string;
}

export interface UpdateCompany {
  planReason?: string | null;
  activity?: BusinessActivity | null;
  name: string;
  legalName: string;
  contactEmail: string;
  country: string;
  plan: CompanyPlan;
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
