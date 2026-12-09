import { Injectable, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import { ApiError } from '../../../api/core/api-error';

/** Estado compartido por las pestañas de Inventario: resumen, permisos y diálogos del encabezado. */
@Injectable()
export class InventoryState {
  private readonly api = inject(WorkshopApi);

  readonly summary = rxResource({ stream: () => this.api.summary() });
  readonly locations = rxResource({ stream: () => this.api.locations() });

  readonly permissions = computed(() => (this.summary.hasValue() ? this.summary.value().permisos : null));
  readonly canManage = computed(() => this.permissions()?.gestionar ?? false);
  readonly canSeeCosts = computed(() => this.permissions()?.verCostos ?? false);

  /** Diálogos que se abren desde el encabezado o desde una fila. */
  readonly entryFor = signal<{ articuloId: string | null } | null>(null);
  readonly editorFor = signal<{ articuloId: string | null } | null>(null);

  /** Contador que las pestañas observan para recargar sus datos tras un cambio. */
  readonly version = signal(0);

  changed(): void {
    this.version.update((v) => v + 1);
    this.summary.reload();
  }
}

export function errorText(error: unknown, fallback = 'No se pudo guardar el cambio.'): string {
  return error instanceof ApiError ? (Object.values(error.errors).flat()[0] ?? error.message) : fallback;
}
