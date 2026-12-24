import { inject } from '@angular/core';
import { CanActivateFn, CanMatchFn, PRIMARY_OUTLET, RedirectCommand, Router, UrlTree } from '@angular/router';
import type { Module, PermissionAction } from '../../interfaces/auth';
import { AuthStore } from './auth-store';
import { readProfileWork } from './work-preferences';
import { Toaster } from '../../shared/toaster';

const returnNavigation = Symbol('returnNavigation');

const PLATFORM_HOMES = { panel: '/plataforma/panel', empresas: '/plataforma/empresas', soporte: '/admin/soporte', estado: '/plataforma/estado' };

/** Donde se activa la verificación en dos pasos cuando ya es obligatoria. */
function twoFactorPath(auth: AuthStore): string | null {
  if (!auth.session()?.rules?.mustEnableTwoFactor) return null;
  return auth.isPlatformAdmin() ? '/plataforma/perfil' : auth.workspace() ? '/app/perfil/seguridad' : null;
}

function initialPath(auth: AuthStore, chooseWorkspace = false): string {
  if (auth.isPlatformAdmin()) return twoFactorPath(auth) ?? PLATFORM_HOMES[auth.session()?.rules?.preferences?.home ?? 'panel'] ?? '/plataforma/panel';
  if (auth.session()?.countOnly) return '/conteo-asignado';
  if (
    !auth.workspace() ||
    (chooseWorkspace && (auth.session()?.workspaces.length ?? 0) > 1 && !auth.support())
  )
    return '/espacios';
  const home = readProfileWork(auth.user()?.id)?.home;
  if (home === 'servicio-tecnico' && auth.can('Service')) return '/app/servicio-tecnico';
  if (home === 'visitas' && (auth.can('Visits') || auth.can('Service'))) return '/app/visitas';
  return auth.can('Home') ? '/app/inicio' : '/app/sin-acceso';
}

export function postLoginDestination(router: Router, auth: AuthStore, value: string | undefined) {
  if (auth.session()?.countOnly) return { url: '/conteo-asignado', options: { replaceUrl: true } };
  const target = safeReturnUrl(router, value);
  return target
    ? { url: target, options: { replaceUrl: true, info: returnNavigation } }
    : { url: initialPath(auth, true), options: { replaceUrl: true } };
}

function safeReturnUrl(router: Router, value: string | undefined): UrlTree | null {
  if (!value || !value.startsWith('/') || value.startsWith('//') || /[\p{Cc}\s\\]/u.test(value))
    return null;
  const tree = router.parseUrl(value);
  const primary = tree.root.children[PRIMARY_OUTLET];
  if (!primary || Object.keys(tree.root.children).length !== 1 || primary.hasChildren())
    return null;
  const segments = primary.segments;
  if (
    segments.some(
      ({ path, parameters }) =>
        !path ||
        path === '.' ||
        path === '..' ||
        /[/\\?#%;\p{Cc}\s]/u.test(path) ||
        Object.keys(parameters).length > 0,
    )
  )
    return null;
  const area = segments[0]?.path;
  return area === 'app' || area === 'plataforma' ||
    (area === 'admin' && segments[1]?.path === 'soporte' && segments.length <= 3) ||
    (area === 'espacios' && segments.length === 1)
    ? tree
    : null;
}

function returnFallback(router: Router, auth: AuthStore): RedirectCommand | null {
  return router.currentNavigation()?.extras.info === returnNavigation
    ? new RedirectCommand(router.parseUrl(initialPath(auth, true)), {
        replaceUrl: true,
        info: null,
      })
    : null;
}

export const upcomingReturnGuard: CanActivateFn = async (route) => {
  const router = inject(Router);
  const auth = inject(AuthStore);
  if (router.currentNavigation()?.extras.info !== returnNavigation) return true;
  const { COMPANY_NAV } = await import('../navigation');
  const module = COMPANY_NAV.find(
    (item) => item.path === route.paramMap.get('module') && item.upcoming,
  );
  if (module?.modules.some((permission) => auth.can(permission))) return true;
  return returnFallback(router, auth) ?? false;
};

export const notFoundReturnGuard: CanActivateFn = () =>
  returnFallback(inject(Router), inject(AuthStore)) ?? true;

async function ensureSession(auth: AuthStore, company = false): Promise<boolean> {
  if (auth.status() === 'unknown' || auth.tokenExpired()) await auth.refresh(company);
  return auth.status() === 'authenticated';
}

export const ownerHomeGuard: CanMatchFn = async () => {
  const auth = inject(AuthStore);
  if (!(await ensureSession(auth, true))) return false;
  const role = auth.workspace()?.role;
  return role === 'CompanyOwner' || role === 'CompanyAdmin';
};

export const authGuard: CanActivateFn = async (_, state) => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (await ensureSession(auth, /^\/app(?:[/?#]|$)/.test(state.url))) {
    if (auth.session()?.countOnly && state.url.split(/[?#]/)[0] !== '/conteo-asignado') return router.parseUrl('/conteo-asignado');
    const secure = twoFactorPath(auth);
    if (secure && !/\/perfil(?:\/|$)/.test(state.url.split(/[?#]/)[0])) return router.parseUrl(secure);
    return true;
  }
  const volver = router.currentNavigation()?.trigger === 'popstate' ? undefined : state.url;
  const motivo = auth.consumeSessionEnd();
  return new RedirectCommand(
    router.createUrlTree(['/ingresar'], { queryParams: { volver, motivo } }),
    { replaceUrl: true },
  );
};

export const anonymousGuard: CanActivateFn = async (route) => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (!(await ensureSession(auth))) {
    const motivo = auth.consumeSessionEnd();
    return motivo
      ? new RedirectCommand(
          router.createUrlTree(['/ingresar'], { queryParams: { ...route.queryParams, motivo } }),
          { replaceUrl: true },
        )
      : true;
  }
  return new RedirectCommand(router.parseUrl(initialPath(auth)), { replaceUrl: true });
};

/** Área de empresa: requiere un espacio activo. El superadministrador va a su panel. */
export const workspaceGuard: CanActivateFn = async () => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  // Los guardas de una ruta corren en paralelo: espera a que la sesión se haya recuperado.
  if (!(await ensureSession(auth, true))) return router.createUrlTree(['/ingresar']);
  if (auth.workspace()) return true;
  // «Adelante» del navegador después de volver a Plataforma: el acceso de soporte puede seguir abierto.
  if (auth.isPlatformAdmin() && (await auth.useOpenSupport())) return true;
  return returnFallback(router, auth) ?? router.parseUrl(initialPath(auth));
};

/** Paso «Tu empresa» de la activación: un colaborador lo salta. */
export const companyOwnerGuard: CanActivateFn = async () => {
  const auth = inject(AuthStore), router = inject(Router);
  if (!(await ensureSession(auth))) return router.createUrlTree(['/ingresar']);
  return !auth.support() && auth.workspace()?.role === 'CompanyOwner' ? true : router.parseUrl('/app');
};

export function canManageTechnicalSettings(auth: AuthStore): boolean {
  const role = auth.workspace()?.role;
  return !auth.support() && (role === 'CompanyAdmin' || role === 'CompanyOwner');
}

export const serviceCustomersGuard: CanActivateFn = () => {
  const auth = inject(AuthStore);
  if (auth.workspace()?.role === 'Technician' && auth.can('Service')) return true;
  const router = inject(Router);
  return returnFallback(router, auth) ?? new RedirectCommand(router.parseUrl('/app/sin-acceso'), { skipLocationChange: true });
};

export const settingsMatch: CanMatchFn = async () => {
  const auth = inject(AuthStore), router = inject(Router), toast = inject(Toaster);
  if (!(await ensureSession(auth, true))) return router.parseUrl('/ingresar');
  if (canManageTechnicalSettings(auth)) return true;
  toast.show('403 · Solo el propietario o un administrador puede configurar la empresa.', 'err');
  return router.parseUrl('/app/sin-acceso');
};

export const technicalSettingsGuard: CanActivateFn = () => {
  const auth = inject(AuthStore);
  if (canManageTechnicalSettings(auth)) return true;
  const router = inject(Router);
  inject(Toaster).show('No tienes permiso para ver la configuración', 'err');
  return new RedirectCommand(router.parseUrl(auth.can('Home') ? '/app/inicio' : '/app/sin-acceso'), { replaceUrl: true });
};

/** «Atrás» desde la empresa: Plataforma usa siempre la sesión de superadministrador, nunca la de soporte. */
let switching: Promise<boolean> | null = null;
function toPlatform(auth: AuthStore): Promise<boolean> {
  return (switching ??= auth.usePlatform().finally(() => (switching = null)));
}

export const platformGuard: CanActivateFn = async () => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (!(await ensureSession(auth))) return router.createUrlTree(['/ingresar']);
  if (auth.support() && !(await toPlatform(auth))) return router.createUrlTree(['/ingresar'], { queryParams: { volver: '/plataforma/panel' } });
  if (auth.isPlatformAdmin()) return true;
  return returnFallback(router, auth) ?? router.parseUrl(initialPath(auth));
};

/** Evita cargar las rutas privadas de plataforma para sesiones que no son de superadministración. */
export const platformCanMatchGuard: CanMatchFn = async () => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (!(await ensureSession(auth))) return router.parseUrl('/ingresar');
  if (auth.support() && !(await toPlatform(auth))) return router.createUrlTree(['/ingresar'], { queryParams: { volver: '/plataforma/panel' } });
  if (auth.isPlatformAdmin()) return true;
  return returnFallback(router, auth) ?? router.parseUrl(initialPath(auth));
};

/**
 * Sin permiso «Ver» del módulo se muestra «No tienes acceso» en la misma dirección (sin cambiar la URL).
 * La API vuelve a validar cada llamada.
 */
export function permissionGuard(...modules: Module[]): CanActivateFn {
  return () => {
    const auth = inject(AuthStore);
    if (modules.some((m) => auth.can(m, 'View'))) return true;
    const router = inject(Router);
    return (
      returnFallback(router, auth) ??
      new RedirectCommand(router.parseUrl('/app/sin-acceso'), { skipLocationChange: true })
    );
  };
}

/** Exige una acción concreta (por ejemplo, «Crear» para registrar una venta). */
export function actionGuard(module: Module, action: PermissionAction): CanActivateFn {
  return () => {
    const auth = inject(AuthStore);
    if (auth.can(module, action)) return true;
    const router = inject(Router);
    return (
      returnFallback(router, auth) ??
      new RedirectCommand(router.parseUrl('/app/sin-acceso'), { skipLocationChange: true })
    );
  };
}
