import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type { ChangePassword, Profile, ProfileNotificationOptions, UpdateProfile } from '../../interfaces/profile';

@Injectable({ providedIn: 'root' })
export class ProfileApi {
  private readonly api = inject(Api);

  get() {
    return this.api.get<Profile>('/profile');
  }

  update(body: UpdateProfile) {
    return this.api.put<Profile>('/profile', body);
  }

  photo(file: File | null) {
    return file ? this.api.post<{ value: string | null }>('/profile/foto', this.media(file)) :
      this.api.delete<{ value: string | null }>('/profile/foto');
  }

  signature(file: Blob | null) {
    return file ? this.api.put<{ value: string | null }>('/profile/firma', this.media(file)) :
      this.api.delete<{ value: string | null }>('/profile/firma');
  }

  private media(file: Blob): FormData {
    const form = new FormData();
    form.append('archivo', file);
    return form;
  }

  requestPhone(telefono: string) {
    return this.api.post<{ enviado: boolean }>('/profile/telefono', { telefono });
  }

  verifyPhone(codigo: string) {
    return this.api.post<{ telefono: string; verificado: boolean }>('/profile/telefono/verificar', { codigo });
  }

  notifications() {
    return this.api.get<ProfileNotificationOptions>('/profile/notificaciones');
  }

  saveNotifications(body: ProfileNotificationOptions) {
    return this.api.put<ProfileNotificationOptions>('/profile/notificaciones', body);
  }

  changePassword(body: ChangePassword) {
    return this.api.post<void>('/profile/password', body);
  }

  revokeSession(id: string) {
    return this.api.post<void>(`/profile/sessions/${id}/revoke`);
  }

  /** Clave para la app autenticadora (verificación en dos pasos). */
  twoFactorSetup() {
    return this.api.get<{ sharedKey: string; authenticatorUri: string }>('/auth/2fa/setup');
  }

  enableTwoFactor(code: string) {
    return this.api.post<void>('/auth/2fa/enable', { code });
  }

  revokeOthers() {
    return this.api.post<void>('/profile/sessions/revoke-others');
  }
}
