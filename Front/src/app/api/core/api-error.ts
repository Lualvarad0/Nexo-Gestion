import { HttpErrorResponse } from '@angular/common/http';
import type { ProblemBody } from '../../interfaces/core/http';

/** Error de la API ya traducido a algo que la interfaz puede mostrar. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
    readonly code: string | null,
    readonly errors: Record<string, string[]>,
  ) {
    super(message);
  }

  /** Primer mensaje de un campo, para mostrarlo bajo el input. */
  field(name: string): string | null {
    return this.errors[name]?.[0] ?? null;
  }
}

export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) return error;
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0)
      return new ApiError(
        0,
        'No hay conexión con el servidor. Revisa tu internet e intenta de nuevo.',
        null,
        {},
      );
    const body = (error.error ?? {}) as ProblemBody;
    return new ApiError(
      error.status,
      body.detail ?? body.title ?? (error.status === 403 ? 'Acceso denegado.' : 'No se pudo completar la solicitud.'),
      body.code ?? null,
      body.errors ?? {},
    );
  }
  return new ApiError(0, 'Ocurrió un error inesperado.', null, {});
}
