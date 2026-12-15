import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import type { VisitStatus } from '../../interfaces/visits';

export type FieldVisitType = 'Instalacion' | 'Mantenimiento' | 'RetiroEntrega' | 'RevisionCotizacion';
export interface FieldVisit {
  acceptsWhatsApp: boolean; consentAnswered: boolean; prefersCall: boolean;
  id: string; codigo: string; clienteId: string; cliente: string; contacto: string | null; telefono: string | null;
  tecnicoId: string; tecnico: string; tipo: FieldVisitType; fecha: string; hora: string; duracionMinutos: number;
  direccion: string; referencia: string | null; latitud: number | null; longitud: number | null;
  descripcion: string; saldo: number; estado: VisitStatus; salioEn: string | null; llegoEn: string | null; finalizoEn: string | null;
  rowVersion: number; orden: string | null; ordenId: string | null; firmada: boolean; cobrado: number; tieneInforme: boolean;
}
export interface FieldVisitOptions { avisos: { reprogramar: boolean; finalizar: boolean; recordar: boolean }; tipos: Record<FieldVisitType, { checks: string[]; speed: boolean }>; formasPago: string[]; entrega: { key: string; title: string }[]; hoy: string }
export interface ScheduleFieldVisit {
  latitud?: number; longitud?: number; clienteId: string; direccion: string; ciudad?: string; provincia?: string; tipo: FieldVisitType;
  fecha: string; hora: string; duracionMinutos: number; tecnicoId: string; contacto: string; telefono: string;
  descripcion: string; saldo: number;
}
interface Movement { aviso?: string; visita: FieldVisit; whatsapp: string | null }

@Injectable({ providedIn: 'root' })
export class FieldVisitsApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/visitas';
  readonly revision = signal(0);

  refresh(): void { this.revision.update(value => value + 1); }
  get(id: string) { return this.http.get<FieldVisit>(this.root + '/' + id); }
  share(id: string) { return this.http.get<{url: string}>(this.root + '/' + id + '/enlace'); }
  report(id: string) { return this.http.get(this.root + '/' + id + '/informe', { responseType: 'blob' }); }

  list(day: string, technician?: string) {
    return this.http.get<FieldVisit[]>(this.root, { params: { desde: day, hasta: day, ...(technician ? { tecnicoId: technician } : {}) } });
  }
  week(inicio: string, technician?: string) {
    return this.http.get<{ fecha: string; total: number }[]>(this.root + '/resumen-semana', {
      params: { inicio, ...(technician ? { tecnicoId: technician } : {}) },
    });
  }
  next(despues: string, technician?: string) {
    return this.http.get<FieldVisit[]>(this.root + '/proximas', { params: { despues, limite: 4, ...(technician ? { tecnicoId: technician } : {}) } });
  }
  position(v: FieldVisit, latitud: number, longitud: number) {
    return this.http.put<FieldVisit>(this.root + '/' + v.id, { ...v, latitud, longitud });
  }
  schedule(body: ScheduleFieldVisit) { return this.http.post<FieldVisit>(this.root, body); }
  configure(types: FieldVisitOptions['tipos'], avisos: FieldVisitOptions['avisos']) {
    return this.http.put<FieldVisitOptions>(this.root + '/configuracion', types, { params: { ...avisos } });
  }
  options() { return this.http.get<FieldVisitOptions>(this.root + '/configuracion'); }
  move(visit: FieldVisit, action: 'salir' | 'llegar' | 'cancelar' | 'reprogramar', body = {}) {
    return this.http.post<Movement>(`${this.root}/${visit.id}/${action}`, { rowVersion: visit.rowVersion, ...body });
  }
  finish(id: string, body: FormData) {
    return this.http.post<Movement>(`${this.root}/${id}/finalizar`, body, { observe: 'events', reportProgress: true });
  }
}
