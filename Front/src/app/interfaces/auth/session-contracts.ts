import type { CompanyStatus, PlanModule } from '../platform';

export type CompanyRole =
  | 'CompanyOwner'
  | 'CompanyAdmin'
  | 'GeneralManager'
  | 'Supervisor'
  | 'Sales'
  | 'Inventory'
  | 'Technician'
  | 'FieldStaff'
  | 'ReadOnly';

export type Module =
  | 'Home'
  | 'Calendar'
  | 'Inventory'
  | 'Tools'
  | 'Purchases'
  | 'CustomerOrders'
  | 'Sales'
  | 'Customers'
  | 'Service'
  | 'Visits'
  | 'Reports'
  | 'Team'
  | 'Settings';

export type PermissionAction = 'View' | 'Create' | 'Edit' | 'Approve' | 'Delete' | 'Export' | 'VerSecretosEquipo' | 'Deliver';

export interface SessionUser {
  photo?: string | null;
  id: string;
  fullName: string;
  email: string;
  initials: string;
  isPlatformAdmin: boolean;
  twoFactorEnabled: boolean;
}

export interface Workspace {
  id: string;
  name: string;
  slug: string;
  role: CompanyRole;
  roleName: string;
  logoInitials: string;
  logoBackground: string;
  status: CompanyStatus;
}

export interface CurrentWorkspace {
  id: string;
  name: string;
  slug: string;
  logoInitials: string;
  logoBackground: string;
  role: CompanyRole | null;
  roleName: string;
  cardSurchargePercent: number;
  timeZone: string;
  currency: string;
  city?: string | null;
  branchCount?: number;
  /** Lo que incluye el plan de la empresa. */
  features?: PlanModule[];
}

export interface SupportInfo {
  asOwner: boolean;
  readOnly: boolean;
  grantId: string;
  reason: string;
  ticket: string | null;
  startedAt: string;
  expiresAt: string;
  extensionMinutes: number;
  /** Lo que queda según el servidor: la cuenta atrás no depende del reloj del equipo. */
  remainingSeconds: number;
}

export interface SupportActivity {
  grantId: string;
  companyName: string;
  reason: string;
  ticket: string | null;
  startedAt: string;
  expiresAt: string;
  reads: number;
  changes: number;
}

export interface SupportStatus {
  serverNow: string;
  open: SupportActivity | null;
  durationMinutes: number;
}

/** Reglas de la plataforma que aplica el navegador. */
export interface SessionRules {
  mustEnableTwoFactor: boolean;
  /** Fecha desde la que será obligatoria, si todavía no la tienes. */
  twoFactorFrom: string | null;
  idleMinutes: number | null;
  preferences: { home: 'panel' | 'empresas' | 'soporte' | 'estado'; hideTestSpaces: boolean; compact: boolean } | null;
}

export interface Session {
  rules?: SessionRules;
  countOnly?: boolean;
  user: SessionUser;
  workspaces: Workspace[];
  workspace: CurrentWorkspace | null;
  permissions: string[];
  support: SupportInfo | null;
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string | null;
  session: Session;
}

/** Estado del enlace de activación. Solo «Valid» trae los datos de la invitación. */
export type ActivationState = 'Valid' | 'Expired' | 'Used' | 'Replaced' | 'Invalid';

export interface ActivationInvitation {
  companyName: string;
  logoInitials: string;
  logoBackground: string;
  email: string;
  firstName: string;
  lastName: string;
  roleName: string;
  isOwner: boolean;
  accountExists: boolean;
  invitedBy: string;
  expiresAt: string;
  message: string | null;
}

/** Datos de quien activa su cuenta por primera vez. */
export interface NewAccount {
  firstName: string;
  lastName: string;
  phone: string;
  acceptTerms: boolean;
}

export interface ActivationView {
  state: ActivationState;
  supportEmail: string;
  invitation: ActivationInvitation | null;
}

export type AuthStatus = 'unknown' | 'anonymous' | 'authenticated';

