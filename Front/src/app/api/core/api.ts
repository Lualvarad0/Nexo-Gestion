import { HttpBackend, HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import { toApiError } from './api-error';
import type { Query } from '../../interfaces/core';

/** Cliente HTTP de /api/v1. Sin dependencias del navegador para reutilizarlo en la app móvil (Capacitor). */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  private readonly sessionHttp = new HttpClient(inject(HttpBackend));
  private readonly base = '/api/v1';

  // Acepta cualquier objeto de filtros (interfaces incluidas); los valores vacíos no se envían.
  get<T>(path: string, query?: Query | object): Observable<T> {
    return this.http
      .get<T>(this.base + path, { params: params(query) })
      .pipe(catchError((e) => throwError(() => toApiError(e))));
  }

  post<T>(path: string, body: unknown = {}): Observable<T> {
    return this.http
      .post<T>(this.base + path, body)
      .pipe(catchError((e) => throwError(() => toApiError(e))));
  }

  /** Las solicitudes de sesión controlan su token y evitan los reintentos del interceptor. */
  postSession<T>(path: string, body: unknown, token: string | null): Observable<T> {
    const headers: Record<string, string> = {};
    if (token) headers['Authorization'] = `Bearer ${token}`;
    return this.sessionHttp
      .post<T>(path, body, { headers })
      .pipe(catchError((e) => throwError(() => toApiError(e))));
  }

  put<T>(path: string, body: unknown): Observable<T> {
    return this.http
      .put<T>(this.base + path, body)
      .pipe(catchError((e) => throwError(() => toApiError(e))));
  }

  delete<T>(path: string): Observable<T> {
    return this.http
      .delete<T>(this.base + path)
      .pipe(catchError((e) => throwError(() => toApiError(e))));
  }
}

function params(query?: Query | object): HttpParams {
  let result = new HttpParams();
  for (const [key, value] of Object.entries(query ?? {}) as [string, unknown][]) {
    if (value !== null && value !== undefined && value !== '')
      result = result.set(key, String(value));
  }
  return result;
}
