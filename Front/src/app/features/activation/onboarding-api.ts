import { Injectable, inject } from '@angular/core';
import { Api } from '../../api/core';
import type { ReceiptFormat } from '../../api/service/intake-api';
import type { BusinessActivity } from '../../interfaces/platform/platform-contracts';

export interface OnboardingContext {
  companyName: string;
  isOwner: boolean;
  invitedBy: string;
  supportEmail: string;
}

export interface OnboardingCompany {
  name: string;
  legalName: string;
  taxId: string;
  city: string;
  phone: string;
  address: string;
  activity: BusinessActivity | null;
  receiptFormat: ReceiptFormat;
  logoInitials: string;
  logoBackground: string;
  logo: string | null;
}

export interface OnboardingCompanyChange {
  name: string;
  legalName: string;
  taxId: string;
  city: string;
  phone: string;
  address: string;
  activity: string;
  receiptFormat: string;
  logo: string | null;
  removeLogo: boolean;
}

/** Pasos posteriores a crear la cuenta. */
@Injectable({ providedIn: 'root' })
export class OnboardingApi {
  private readonly api = inject(Api);

  context() {
    return this.api.get<OnboardingContext>('/onboarding');
  }

  company() {
    return this.api.get<OnboardingCompany>('/onboarding/company');
  }

  saveCompany(change: OnboardingCompanyChange) {
    return this.api.put<OnboardingCompany>('/onboarding/company', change);
  }
}
