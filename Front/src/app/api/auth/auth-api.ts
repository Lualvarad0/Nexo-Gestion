import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { ActivationView, AuthResponse, NewAccount } from '../../interfaces/auth';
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
    durationMinutes: number,
    ticket: string | null,
    token: string | null,
    mode: { asOwner: boolean; readOnly: boolean },
  ) {
    return this.call(
      `/api/v1/platform/companies/${companyId}/support-access`,
      { reason, durationMinutes, ticket, ...mode },
      token,
    );
  }

  extendSupport(reason: string, durationMinutes: number, token: string | null) {
    return this.call('/api/v1/auth/support/extend', { reason, durationMinutes }, token);
  }

  endSupport(token: string | null) {
    return this.call('/api/v1/auth/support/end', {}, token);
  }

  refresh() {
    return this.call('/api/v1/auth/refresh', {});
  }

  logout(token: string | null) {
    return this.call('/api/v1/auth/logout', {}, token);
  }

  private call(path: string, body: unknown, token: string | null = null): Promise<AuthResponse> {
    return firstValueFrom(this.api.postSession<AuthResponse>(path, body, token));
  }
}
