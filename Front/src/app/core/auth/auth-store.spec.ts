import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { AuthResponse } from '../../interfaces/auth';
import { AuthStore } from './auth-store';

const response = (permissions: string[]): AuthResponse => ({
  accessToken: 'token-1',
  accessTokenExpiresAt: '2026-12-01T15:15:00Z',
  refreshToken: null,
  session: {
    user: { id: 'u1', fullName: 'Marco Vélez', email: 'mvelez@tecnosur.ec', initials: 'MV', isPlatformAdmin: false, twoFactorEnabled: false },
    workspaces: [],
    workspace: {
      id: 'c1', name: 'TecnoSur', slug: 'ws-tecnosur', logoInitials: 'TS', logoBackground: '#0F766E', role: 'Technician',
      roleName: 'Técnico', cardSurchargePercent: 6, timeZone: 'America/Guayaquil', currency: 'USD',
    },
    permissions,
    support: null,
  },
});

describe('AuthStore', () => {
  let store: AuthStore;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    store = TestBed.inject(AuthStore);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('keeps the access token in memory and exposes permissions', async () => {
    const login = store.login('mvelez@tecnosur.ec', 'clave');
    http.expectOne('/api/v1/auth/login').flush(response(['Home.View', 'Service.View', 'Tools.View']));
    await login;

    expect(store.status()).toBe('authenticated');
    expect(store.token()).toBe('token-1');
    expect(store.can('Service')).toBe(true);
    expect(store.can('Inventory')).toBe(false);
    expect(store.can('Tools', 'Edit')).toBe(false);
  });

  it('shares a single refresh between concurrent callers', async () => {
    const first = store.refresh();
    const second = store.refresh();
    http.expectOne('/api/v1/auth/refresh').flush(response(['Home.View']));
    expect(await first).toBe(true);
    expect(await second).toBe(true);
  });

  it('goes back to the platform session when the support session ends', async () => {
    const support = response(['Home.View']);
    support.session.support = { asOwner: false, readOnly: true, grantId: 'g1', reason: 'Revisión', ticket: null, startedAt: '2026-12-01T15:00:00Z',
      expiresAt: '2026-12-01T16:00:00Z', extensionMinutes: 15, remainingSeconds: 3600 };
    const entering = store.startSupport('c1', 'Revisión', null);
    http.expectOne('/api/v1/platform/companies/c1/support-access').flush(support);
    await entering;

    const refresh = store.refresh();
    const first = http.expectOne('/api/v1/auth/refresh');
    expect(first.request.body).toEqual({ support: true });
    first.flush({ code: 'support.expired', detail: 'La sesión de soporte en TecnoSur terminó' }, { status: 401, statusText: 'Unauthorized' });
    await new Promise((done) => setTimeout(done));
    expect(store.supportEnded()).toBeNull();
    const platform = response([]);
    platform.session.workspace = null;
    platform.session.user.isPlatformAdmin = true;
    const second = http.expectOne('/api/v1/auth/refresh');
    expect(second.request.body).toEqual({ support: false });
    second.flush(platform);
    expect(await refresh).toBe(false);
    expect(store.isPlatformAdmin()).toBe(true);
    expect(store.supportEnded()).toBe('La sesión de soporte en TecnoSur terminó');
  });

  it('becomes anonymous when the refresh cookie is no longer valid', async () => {
    const refresh = store.refresh();
    http.expectOne('/api/v1/auth/refresh').flush({ detail: 'Tu sesión terminó.' }, { status: 401, statusText: 'Unauthorized' });
    expect(await refresh).toBe(false);
    expect(store.status()).toBe('anonymous');
    expect(store.token()).toBeNull();
  });
});
