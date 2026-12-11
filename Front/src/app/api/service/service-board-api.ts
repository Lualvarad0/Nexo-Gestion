import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { ServiceStatus } from '../../interfaces/service';

export interface BoardSettings { umbralAmbarDias: number; umbralRojoDias: number; garantiaDiasDefault: number; permiteRepararSinAprobacion: boolean }
export interface BoardPerson { id: string; name: string; iniciales?: string }
export interface BoardOrder {
  id: string; codigo: string; tipoEquipo: string; marca: string; modelo: string; serie: string;
  cliente: string; identificacion: string; falla: string; tecnico: BoardPerson; urgente: boolean;
  estado: ServiceStatus; estadoDesde: string; diasEnEstado: number; creadoEn: string; garantiaHasta: string | null;
  trabajo: string; monto: number; saldo: number; rowVersion: number; estadoPresupuesto: string | null; garantiaAplicable: boolean;
  /** Inventario: la orden espera un repuesto sin stock (no es un estado). */
  esperandoRepuesto?: boolean; notaRepuesto?: string | null;
}
export interface BoardColumn { estado: ServiceStatus; total: number; atrasadas: number; criticas: number; items: BoardOrder[] }
export interface BoardView { columnas: BoardColumn[]; tecnicos: BoardPerson[]; configuracion: BoardSettings }
export interface BoardPage { items: BoardOrder[]; total: number; pagina: number; tamano: number }
export interface BoardHistory { items: BoardOrder[]; garantiaVigenteHasta: string | null }
export type Requirement = 'presupuesto' | 'informe' | 'entrega';
export interface Transition { hacia: ServiceStatus; requiere: Requirement | null }
export interface BoardMoved { eventoId: string; orden: BoardOrder }
export interface BoardFilters { q: string; tecnicoId: string; prioridad: string; sucursalId?: string }
export interface BoardMovement {
  hacia: ServiceStatus; rowVersion: number;
  presupuesto?: { monto: number; detalle: string };
  informe?: { trabajoRealizado: string; garantiaDias: number };
  entrega?: { recibeNombre: string; recibeCedula: string; formaPago: string | null };
}

@Injectable({ providedIn: 'root' })
export class ServiceBoardApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/servicio';

  board(filters: BoardFilters) {
    return this.http.get<BoardView>(this.root + '/tablero', { params: this.params(filters) });
  }
  list(filters: BoardFilters, estado: string, orden: string, pagina: number) {
    return this.http.get<BoardPage>(this.root + '/ordenes', { params: this.params(filters).set('orden', orden)
      .set('pagina', pagina).set('tamano', 25).appendAll(estado ? { estado } : {}) });
  }
  history(serie: string) { return this.http.get<BoardHistory>(this.root + '/historial-serie', { params: { serie } }); }
  transitions() { return this.http.get<Record<ServiceStatus, Transition[]>>(this.root + '/transiciones'); }
  settings() { return this.http.get<BoardSettings>(this.root + '/configuracion'); }
  saveSettings(body: BoardSettings) { return this.http.put<BoardSettings>(this.root + '/configuracion', body); }
  move(id: string, body: BoardMovement) { return this.http.post<BoardMoved>(this.root + '/ordenes/' + id + '/estado', body); }
  undo(id: string, eventoId: string) { return this.http.post<BoardOrder>(this.root + '/ordenes/' + id + '/deshacer', { eventoId }); }
  decide(id: string, aprobado: boolean, rowVersion: number) {
    return this.http.post<BoardOrder>(this.root + '/ordenes/' + id + '/presupuesto/respuesta', { aprobado, rowVersion });
  }

  private params(filters: BoardFilters): HttpParams {
    return new HttpParams({ fromObject: Object.fromEntries(Object.entries(filters).filter(([, value]) => value)) });
  }
}
