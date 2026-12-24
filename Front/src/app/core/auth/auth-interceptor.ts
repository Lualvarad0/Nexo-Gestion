import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { Injector, inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthStore } from './auth-store';

const withToken = (request: HttpRequest<unknown>, token: string | null) =>
  token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;

const isUnauthorized = (error: unknown): error is HttpErrorResponse =>
  error instanceof HttpErrorResponse && error.status === 401;

/** Renueva una vez por sesión ante un 401 y repite la petición con el token vigente. */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/')) return next(request);
  const auth = inject(AuthStore);
  const router = inject(Router);
  const injector = inject(Injector);
  const token = auth.token();
  const revision = auth.sessionRevision();
  const sameSession = () =>
    auth.sessionRevision() === revision && auth.status() === 'authenticated';
  const redirectIfExpired = () => {
    const motivo = auth.consumeSessionEnd();
    if (motivo) {
      void router.navigate(['/ingresar'], { queryParams: { motivo }, replaceUrl: true });
    }
  };

  return next(withToken(request, token)).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 403 && error.error?.code === 'count.only' && sameSession()) {
        void auth.refresh().then(ok => {
          if (ok && auth.session()?.countOnly && !router.url.startsWith('/conteo-asignado')) {
            void router.navigateByUrl('/conteo-asignado', { replaceUrl: true });
          }
        });
        return throwError(() => error);
      }
      if (error instanceof HttpErrorResponse && error.status === 403 && sameSession()) {
        // Acción crítica: se confirma la contraseña y se repite la misma petición.
        if (error.headers.get('X-Nexo-Confirm') === 'password') {
          return from(import('./password-confirm').then((m) => injector.get(m.PasswordConfirm).ask())).pipe(
            switchMap((ok) => (ok && sameSession() ? next(withToken(request, auth.token())) : throwError(() => error))),
          );
        }
        if (error.error?.code === 'auth.two_factor_required' && !auth.session()?.rules?.mustEnableTwoFactor) {
          void auth.refresh().then((ok) => { if (ok) void router.navigateByUrl(auth.isPlatformAdmin() ? '/plataforma/perfil' : '/app/perfil/seguridad'); });
        }
      }
      if (
        !token ||
        !isUnauthorized(error) ||
        !sameSession() ||
        request.url.startsWith('/api/v1/auth/invitations/')
      ) {
        return throwError(() => error);
      }
      const renewed = auth.token() === token ? auth.refresh() : Promise.resolve(true);
      return from(renewed).pipe(
        switchMap((ok) => {
          if (!ok || !sameSession()) {
            redirectIfExpired();
            return throwError(() => error);
          }
          const retryToken = auth.token();
          return next(withToken(request, retryToken)).pipe(
            catchError((retryError: unknown) => {
              if (isUnauthorized(retryError) && sameSession() && auth.token() === retryToken) {
                auth.expire();
                redirectIfExpired();
              }
              return throwError(() => retryError);
            }),
          );
        }),
      );
    }),
  );
};
