import { Injectable, computed, inject, signal } from '@angular/core';
import { ApiError } from '../../api/core';
import type { PlanModule } from '../../interfaces/platform';
import { AuthApi } from '../../api/auth';
import type {
  AuthResponse,
  AuthStatus,
  Module,
  NewAccount,
  PermissionAction,
  Session,
} from '../../interfaces/auth';

/**
 * Estado de la sesión. El access token vive solo en memoria; el refresh token lo guarda el navegador en una cookie
 * HttpOnly. En la app móvil (Capacitor) se cambiará por almacenamiento seguro sin tocar el resto de la interfaz.
 */
@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly api = inject(AuthApi);
  private refreshing: Promise<boolean> | null = null;

  private readonly _session = signal<Session | null>(null);
  private readonly _status = signal<AuthStatus>('unknown');
  private sessionVersion = 0;
  private expiresAt = 0;
  private sessionEnd: 'sesion' | 'acceso' | undefined;
  private accessToken: string | null = null;

  readonly session = this._session.asReadonly();
  readonly status = this._status.asReadonly();
  readonly user = computed(() => this._session()?.user ?? null);
  readonly workspace = computed(() => this._session()?.workspace ?? null);
  readonly isPlatformAdmin = computed(
    () => !!this._session()?.user.isPlatformAdmin && !this._session()?.workspace,
  );
  readonly support = computed(() => this._session()?.support ?? null);
  private readonly permissions = computed(() => new Set(this._session()?.permissions ?? []));

  token(): string | null {
    return this.accessToken;
  }

  sessionRevision(): number {
    return this.sessionVersion;
  }

  expire(): void {
    this.endSession('sesion');
  }

  consumeSessionEnd(): 'sesion' | 'acceso' | undefined {
    const reason = this.sessionEnd;
    this.sessionEnd = undefined;
    return reason;
  }

  tokenExpired(): boolean {
    return this.status() === 'authenticated' && this.expiresAt <= Date.now();
  }

  can(module: Module, action: PermissionAction = 'View'): boolean {
    return this.permissions().has(`${module}.${action}`);
  }

  /** Si el plan de la empresa incluye esa función. */
  includes(feature: PlanModule): boolean {
    return this.workspace()?.features?.includes(feature) ?? true;
  }

  async login(email: string, password: string, totpCode?: string): Promise<Session> {
    return this.updateSession(this.api.login(email, password, totpCode));
  }

  async acceptInvitation(token: string, password: string, account: NewAccount | null): Promise<Session> {
    return this.updateSession(this.api.acceptInvitation(token, password, account));
  }

  async switchCompany(companyId: string): Promise<Session> {
    return this.updateSession(this.api.switchCompany(companyId, this.accessToken));
  }

  async startSupport(
    companyId: string,
    reason: string,
    durationMinutes: number,
    ticket: string | null,
    mode = { asOwner: false, readOnly: true },
  ): Promise<Session> {
    return this.updateSession(
      this.api.startSupport(companyId, reason, durationMinutes, ticket, this.accessToken, mode),
    );
  }

  async extendSupport(reason: string, durationMinutes: number): Promise<Session> {
    return this.updateSession(this.api.extendSupport(reason, durationMinutes, this.accessToken));
  }

  async endSupport(): Promise<Session> {
    return this.updateSession(this.api.endSupport(this.accessToken));
  }

  /** Renueva el access token con la cookie. Varias llamadas simultáneas comparten una sola renovación. */
  refresh(): Promise<boolean> {
    if (this.status() === 'anonymous') return Promise.resolve(false);
    const version = this.sessionVersion;
    this.refreshing ??= this.api
      .refresh()
      .then((auth) => {
        if (version !== this.sessionVersion) return false;
        this.apply(auth);
        return true;
      })
      .catch((error: unknown) => {
        if (version === this.sessionVersion) {
          if (error instanceof ApiError && error.status === 403) this.endSession('acceso');
          else if (this.status() === 'authenticated') this.expire();
          else this.clear();
        }
        return false;
      })
      .finally(() => (this.refreshing = null));
    return this.refreshing;
  }

  revalidateRestoredSession(): Promise<boolean> {
    if (this.status() === 'anonymous') return Promise.resolve(false);
    this._status.set('unknown');
    return this.refresh();
  }

  async logout(): Promise<void> {
    const token = this.accessToken;
    const refresh = this.refreshing;
    this.clear();
    try {
      // El refresh puede rotar la cookie. Revoca la que quede vigente al terminar.
      await refresh;
      await this.api.logout(token);
    } catch {
      // La sesión local se cierra igual.
    }
  }

  clear(): void {
    this.sessionVersion++;
    this.sessionEnd = undefined;
    this.expiresAt = 0;
    this.accessToken = null;
    this._session.set(null);
    this._status.set('anonymous');
  }

  private endSession(reason: 'sesion' | 'acceso'): void {
    this.clear();
    this.sessionEnd = reason;
  }

  private async updateSession(request: Promise<AuthResponse>): Promise<Session> {
    const version = this.sessionVersion;
    const response = await request;
    if (version !== this.sessionVersion) throw new ApiError(401, 'La sesión cambió.', null, {});
    this.sessionVersion++;
    return this.apply(response);
  }

  private apply(auth: AuthResponse): Session {
    this.sessionEnd = undefined;
    this.expiresAt = Date.parse(auth.accessTokenExpiresAt);
    this.accessToken = auth.accessToken;
    this._session.set(auth.session);
    this._status.set('authenticated');
    return auth.session;
  }
}
