import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { type Observable, catchError, throwError } from 'rxjs';
import type {
  ArticlePage, ArticleQuery, ArticleRow, ArticleSearchResult, InventorySettings, InventorySummary, Kit, LocationOption,
  LoanDestination, Materials, MovementQuery, MovementRow, Recipe, RegisterAdjustment, RegisterEntry, RegisterTransfer,
  ReplenishmentRequest, SaveArticle, SaveMaterials, SaveRecipe, SaveWorkshopTool, ToolHistory, ToolRow, ToolsView,
} from '../../interfaces/inventory/workshop-contracts';
import { toApiError } from '../core/api-error';

/** Cliente de /api/inventario (inventario de taller) y de los materiales de órdenes y visitas. */
@Injectable({ providedIn: 'root' })
export class WorkshopApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/inventario';

  summary() { return this.get<InventorySummary>('/resumen'); }
  articles(query: Partial<ArticleQuery>) { return this.get<ArticlePage>('/articulos', query); }
  article(id: string) { return this.get<ArticleRow>('/articulos/' + id); }
  saveArticle(id: string | null, body: SaveArticle) {
    return id ? this.put<ArticleRow>('/articulos/' + id, body) : this.post<ArticleRow>('/articulos', body);
  }
  setActive(id: string, active: boolean) { return this.post<ArticleRow>(`/articulos/${id}/${active ? 'activar' : 'desactivar'}`); }
  search(q: string, ubicacionId: string | null) { return this.get<ArticleSearchResult[]>('/articulos/buscar', { q, ubicacionId }); }

  entry(body: RegisterEntry) { return this.post<void>('/entradas', body); }
  transfer(body: RegisterTransfer) { return this.post<void>('/traspasos', body); }
  adjust(body: RegisterAdjustment) { return this.post<void>('/ajustes', body); }
  movements(query: Partial<MovementQuery>) { return this.get<MovementRow[]>('/movimientos', query); }

  locations() { return this.get<LocationOption[]>('/ubicaciones'); }
  myKit() { return this.get<Kit>('/kits/mio'); }
  kit(id: string) { return this.get<Kit>('/kits/' + id); }
  saveKitTargets(id: string, lineas: { articuloId: string; ideal: number }[]) { return this.put<Kit>(`/kits/${id}/ideal`, { lineas }); }
  requestReplenishment(id: string, nota: string | null) { return this.post<Kit>(`/kits/${id}/solicitar-reposicion`, { nota }); }
  pendingRequests() { return this.get<ReplenishmentRequest[]>('/kits/solicitudes'); }

  tools(estado: string) { return this.get<ToolsView>('/herramientas', { estado }); }
  saveTool(id: string | null, body: SaveWorkshopTool) {
    return id ? this.put<ToolRow>('/herramientas/' + id, body) : this.post<ToolRow>('/herramientas', body);
  }
  lend(id: string, usuarioId: string, destino: LoanDestination, devolverEl: string | null) {
    return this.post<ToolRow>(`/herramientas/${id}/prestar`, { usuarioId, destino, devolverEl });
  }
  giveBack(id: string, estado: string, observaciones: string | null) {
    return this.post<ToolRow>(`/herramientas/${id}/devolver`, { estado, observaciones });
  }
  toMaintenance(id: string, observaciones: string | null) {
    return this.post<ToolRow>(`/herramientas/${id}/enviar-mantenimiento`, { observaciones, proximoMantenimiento: null });
  }
  fromMaintenance(id: string, proximoMantenimiento: string | null) {
    return this.post<ToolRow>(`/herramientas/${id}/recibir-mantenimiento`, { observaciones: null, proximoMantenimiento });
  }
  retire(id: string, motivo: string) { return this.post<ToolRow>(`/herramientas/${id}/dar-de-baja`, { motivo }); }
  toolHistory(id: string) { return this.get<ToolHistory>(`/herramientas/${id}/historial`); }

  recipes() { return this.get<Recipe[]>('/recetas'); }
  saveRecipe(id: string | null, body: SaveRecipe) {
    return id ? this.put<void>('/recetas/' + id, body) : this.post<void>('/recetas', body);
  }
  deleteRecipe(id: string) { return this.http.delete<void>(this.root + '/recetas/' + id).pipe(catchError((e) => throwError(() => toApiError(e)))); }
  settings() { return this.get<InventorySettings>('/configuracion'); }
  saveSettings(body: InventorySettings) { return this.put<InventorySettings>('/configuracion', body); }

  /** Materiales de una orden (`orden`) o de una visita (`visita`). */
  materials(kind: 'orden' | 'visita', id: string) { return this.abs<Materials>('get', this.materialsPath(kind, id)); }
  saveMaterials(kind: 'orden' | 'visita', id: string, body: SaveMaterials) {
    return this.abs<Materials>('put', this.materialsPath(kind, id), body);
  }
  confirmMaterials(kind: 'orden' | 'visita', id: string) { return this.abs<Materials>('post', this.materialsPath(kind, id) + '/confirmar', {}); }
  waitForPart(orderId: string, articuloId: string, nota: string | null) {
    return this.abs<Materials>('post', this.materialsPath('orden', orderId) + '/esperar-repuesto', { articuloId, nota });
  }

  private materialsPath(kind: 'orden' | 'visita', id: string): string {
    return kind === 'orden' ? `/api/servicio/ordenes/${id}/materiales` : `/api/visitas/${id}/materiales`;
  }

  private abs<T>(method: 'get' | 'put' | 'post', url: string, body?: unknown): Observable<T> {
    const request = method === 'get' ? this.http.get<T>(url) : method === 'put' ? this.http.put<T>(url, body) : this.http.post<T>(url, body);
    return request.pipe(catchError((e) => throwError(() => toApiError(e))));
  }

  private get<T>(path: string, query?: object): Observable<T> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query ?? {}) as [string, unknown][])
      if (value !== null && value !== undefined && value !== '') params = params.set(key, String(value));
    return this.http.get<T>(this.root + path, { params }).pipe(catchError((e) => throwError(() => toApiError(e))));
  }

  private post<T>(path: string, body: unknown = {}): Observable<T> {
    return this.http.post<T>(this.root + path, body).pipe(catchError((e) => throwError(() => toApiError(e))));
  }

  private put<T>(path: string, body: unknown): Observable<T> {
    return this.http.put<T>(this.root + path, body).pipe(catchError((e) => throwError(() => toApiError(e))));
  }
}
