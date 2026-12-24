import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { ActivationView, AuthResponse, NewAccount, SupportStatus } from '../../interfaces/auth';
import { Api } from '../core';

@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly api = inject(Api);

  openActivation(token: string) {
    return this.api.post<ActivationView>('/auth/invitations/open', { token });
  }

  requestActivationLink(token: string, email: string | null) {
    return this.api.post<void>('/auth/invitations/request-link', { token, email });
  }

  login(email: string, password: string, totpCode?: string) {
    return this.call('/api/v1/auth/login', { email, password, totpCode: totpCode || null });
  }

  acceptInvitation(token: string, password: string, account: NewAccount | null) {
    return this.call('/api/v1/auth/invitations/accept', { token, password, account });
  }

  switchCompany(companyId: string, token: string | null) {
    return this.call('/api/v1/auth/switch-company', { companyId }, token);
  }

  startSupport(
    companyId: string,
    reason: string,
    ticket: string | null,
    asOwner: boolean,
    token: string | null,
  ) {
    return this.call(
      `/api/v1/platform/companies/${companyId}/support-access`,
      { reason, ticket, asOwner },
      token,
    );
  }

  supportStatus() {
    return firstValueFrom(this.api.get<SupportStatus>('/auth/support'));
  }

  resumeSupport(token: string | null) {
    return this.call('/api/v1/auth/support/resume', {}, token);
  }

  extendSupport(token: string | null) {
    return this.call('/api/v1/auth/support/extend', {}, token);
  }

  endSupport(token: string | null) {
    return this.call('/api/v1/auth/support/end', {}, token);
  }

  /** Verdadero: la sesión de soporte. Falso: la principal. Nulo: la de soporte si este navegador tiene una. */
  refresh(support: boolean | null) {
    return this.call('/api/v1/auth/refresh', { support });
  }

  logout(token: string | null) {
    return this.call('/api/v1/auth/logout', {}, token);
  }

  private call(path: string, body: unknown, token: string | null = null): Promise<AuthResponse> {
    return firstValueFrom(this.api.postSession<AuthResponse>(path, body, token));
  }
}
