import { Injectable, Injector, computed, inject, signal } from '@angular/core';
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
  private readonly injector = inject(Injector);
  private refreshing: Promise<boolean> | null = null;

  private readonly _session = signal<Session | null>(null);
  private readonly _status = signal<AuthStatus>('unknown');
  private sessionVersion = 0;
  private expiresAt = 0;
  private sessionEnd: 'sesion' | 'acceso' | undefined;
  private accessToken: string | null = null;
  private readonly _supportEndsAt = signal(0);
  private readonly _supportEnded = signal<string | null>(null);

  readonly session = this._session.asReadonly();
  readonly status = this._status.asReadonly();
  readonly user = computed(() => this._session()?.user ?? null);
  readonly workspace = computed(() => this._session()?.workspace ?? null);
  readonly isPlatformAdmin = computed(
    () => !!this._session()?.user.isPlatformAdmin && !this._session()?.workspace,
  );
  readonly support = computed(() => this._session()?.support ?? null);
  /** Instante, en el reloj de este equipo, en que vence el acceso de soporte. */
  readonly supportEndsAt = this._supportEndsAt.asReadonly();
  /** Aviso de que el acceso de soporte de esta pestaña terminó sin que nadie lo cerrara aquí. */
  readonly supportEnded = this._supportEnded.asReadonly();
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

  async startSupport(companyId: string, reason: string, ticket: string | null, asOwner = false): Promise<Session> {
    const start = () => this.updateSession(this.api.startSupport(companyId, reason, ticket, asOwner, this.accessToken));
    try {
      return await start();
    } catch (error) {
      if (!(error instanceof ApiError) || error.code !== 'auth.confirm_password') throw error;
      const { PasswordConfirm } = await import('./password-confirm');
      if (!(await this.injector.get(PasswordConfirm).ask())) throw error;
      return start();
    }
  }

  async resumeSupport(): Promise<Session> {
    return this.updateSession(this.api.resumeSupport(this.accessToken));
  }

  async extendSupport(): Promise<Session> {
    if (this.tokenExpired()) await this.refresh();
    return this.updateSession(this.api.extendSupport(this.accessToken));
  }

  /** Cierra el acceso en el servidor y recupera la sesión de Plataforma, que nunca se cerró. */
  async endSupport(): Promise<boolean> {
    if (this.tokenExpired()) await this.refresh();
    else await this.refreshing;
    if (!this.support()) return this.isPlatformAdmin();
    try {
      await this.api.endSupport(this.accessToken);
    } catch (error) {
      // Ya estaba cerrado (otra pestaña o el vencimiento): el resultado es el mismo.
      if (!(error instanceof ApiError) || (error.status !== 401 && error.status !== 409)) throw error;
    }
    return this.usePlatform();
  }

  /** Pasa esta pestaña a la sesión principal sin cerrar el acceso de soporte. */
  async usePlatform(): Promise<boolean> {
    try {
      await this.updateSession(this.api.refresh(false));
      return true;
    } catch {
      this.clear();
      return false;
    }
  }

  /** Vuelve al acceso de soporte que este navegador tenga abierto. Si no hay, la sesión no cambia. */
  async useOpenSupport(): Promise<boolean> {
    try {
      await this.updateSession(this.api.refresh(true));
      return true;
    } catch {
      return false;
    }
  }

  acknowledgeSupportEnd(): void {
    this._supportEnded.set(null);
  }

  /**
   * Renueva el access token con la cookie. Varias llamadas simultáneas comparten una sola renovación.
   * @param company Solo importa al cargar la página: dentro de la app de la empresa se prefiere la sesión de soporte.
   */
  refresh(company = false): Promise<boolean> {
    if (this.status() === 'anonymous') return Promise.resolve(false);
    const version = this.sessionVersion;
    const current = this._session();
    let ended: string | null = null;
    this.refreshing ??= this.api
      .refresh(current ? !!current.support : company ? null : false)
      .catch((error: unknown) => {
        const code = error instanceof ApiError && error.status === 401 ? error.code : null;
        if (version !== this.sessionVersion || (!current?.support && code !== 'support.expired')) throw error;
        if (!(error instanceof ApiError) || error.status !== 401) throw error;
        ended = (code === 'support.expired' ? error.message : `La sesión de soporte en ${current?.workspace?.name ?? 'la empresa'} terminó`);
        return this.api.refresh(false);
      })
      .then((auth) => {
        if (version !== this.sessionVersion) return false;
        this.apply(auth);
        // El aviso va después: quien lo atiende necesita saber si Plataforma sigue abierta.
        this._supportEnded.set(ended);
        return !ended;
      })
      .catch((error: unknown) => {
        if (version === this.sessionVersion) {
          if (ended) {
            this.clear();
            this._supportEnded.set(ended);
          } else if (error instanceof ApiError && error.status === 403) this.endSession('acceso');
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
    const support = auth.session.support;
    this._supportEndsAt.set(support ? Date.now() + support.remainingSeconds * 1000 : 0);
    this._session.set(auth.session);
    this._status.set('authenticated');
    return auth.session;
  }
}
