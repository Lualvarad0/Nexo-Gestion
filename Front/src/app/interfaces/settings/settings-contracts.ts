export type DataSource = 'Manual' | 'FileImport';

export interface ServiceTicketOptions {
  title: string;
  importantNotes: string;
  footer: string | null;
  showLogo: boolean;
  showSignatures: boolean;
  showPrices: boolean;
  copies: 1 | 2;
}

export interface ReviewFee {
  deviceType: string;
  amount: number;
}

export interface PickupReminder {
  subject: string;
  body: string;
}

export interface TechnicalPreferences {
  workshopFocus?: 'General' | 'Mobile' | 'Computing' | null;
  serviceVat?: number | null;
  generalReviewFee: number | null;
  deviceFees: ReviewFee[];
  ticketLogo: string | null;
  reminder?: PickupReminder | null;
  paymentMethods?: string[] | null;
}

export interface PrintProfile {
  name: string;
  legalName: string;
  taxId: string | null;
  address: string | null;
  city: string | null;
  phone: string | null;
  contactEmail: string;
  logoInitials: string;
  logoBackground: string;
  logoDataUrl: string | null;
  serviceTicket: ServiceTicketOptions;
  technical?: TechnicalPreferences;
}

export interface CompanySettings extends PrintProfile {
  customerSource: DataSource;
  productSource: DataSource;
}

export interface ImportResult {
  created: number;
  updated: number;
  errors: { row: number; message: string }[];
}
