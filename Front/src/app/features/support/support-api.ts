import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

export type TicketType = 'Error' | 'Sugerencia' | 'Consulta';
export type TicketPriority = 'Baja' | 'Media' | 'Alta';
export type TicketStatus = 'Abierto' | 'EnRevision' | 'EsperandoRespuesta' | 'Resuelto' | 'Cerrado';

export const STATUS_LABELS: Record<TicketStatus, string> = {
  Abierto: 'Abierto', EnRevision: 'En revisión', EsperandoRespuesta: 'Esperando tu respuesta',
  Resuelto: 'Resuelto', Cerrado: 'Cerrado',
};
export const STATUS_TONES: Record<TicketStatus, string> = {
  Abierto: 'blue', EnRevision: 'violet', EsperandoRespuesta: 'amber', Resuelto: 'green', Cerrado: 'teal',
};
export const TICKET_STATUSES = Object.keys(STATUS_LABELS) as TicketStatus[];

export interface TicketSummary {
  reportados: number;
  pendientes: number;
  enRevision: number;
  resueltos: number;
  resueltosMes: number;
  noLeidos: number;
  puedeVerEmpresa: boolean;
  primeraRespuestaMinutos: number | null;
  resolucionMinutos: number | null;
}
export interface TicketRow {
  id: string;
  codigo: string;
  empresaId: string;
  empresa: string | null;
  usuarioId: string;
  tipo: TicketType;
  modulo: string;
  prioridad: TicketPriority;
  estado: TicketStatus;
  asunto: string;
  ultimoMensaje: string | null;
  ultimoAutor?: string | null;
  actualizadoEn: string;
  creadoEn: string;
  noLeido: boolean;
}
export interface TechnicalData {
  ruta?: string;
  navegador?: string;
  sistema?: string;
  resolucion?: string;
  version?: string;
  fecha?: string;
}
export interface TicketDetail {
  ticket: TicketRow;
  asignadoAId: string | null;
  asignadoA: string | null;
  usuario: string;
  datosTecnicos: TechnicalData | null;
  puedeResponder: boolean;
  puedeReabrir: boolean;
  calificacion: number | null;
}
export interface TicketAttachment {
  id: string;
  nombreArchivo: string;
  url: string;
  tipoMime: string;
  tamanoBytes: number;
}
export interface TicketEntry {
  id: string;
  creadoEn: string;
  contenido: string | null;
  esSoporte: boolean;
  esNotaInterna: boolean;
  leido: boolean;
  evento: 'EstadoCambiado' | 'PrioridadCambiada' | 'Asignado' | null;
  valorNuevo: string | null;
  autorId: string | null;
  adjuntos: TicketAttachment[];
}
export interface TicketThread {
  entradas: TicketEntry[];
  antesDe: string | null;
}
export interface TicketPage {
  items: TicketRow[];
  page: number;
  pageSize: number;
  total: number;
}
export interface TicketOption { id: string; nombre: string }
interface Options { empresas: TicketOption[]; agentes: TicketOption[] }
interface Destination { id: string; empresaId: string; usuarioId: string }
export interface TicketPatch {
  estado?: TicketStatus;
  prioridad?: TicketPriority;
  asignadoAId?: string | null;
  cambiarAsignacion?: boolean;
}

@Injectable({ providedIn: 'root' })
export class SupportApi {
  private readonly http = inject(HttpClient);

  private base(admin: boolean): string { return admin ? '/api/admin/soporte' : '/api/soporte'; }

  summary(admin: boolean, company = false) {
    return this.http.get<TicketSummary>(this.base(admin) + '/resumen', { params: { empresa: company } });
  }
  list(admin: boolean, filters: Record<string, string | number | boolean>) {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filters)) {
      if (value !== '') params = params.set(key, String(value));
    }
    return this.http.get<TicketPage>(this.base(admin) + '/tickets', { params });
  }
  options() { return this.http.get<Options>(this.base(true) + '/opciones'); }
  detail(admin: boolean, id: string) {
    return this.http.get<TicketDetail>(this.base(admin) + '/tickets/' + id);
  }
  thread(admin: boolean, id: string, before?: string) {
    return this.http.get<TicketThread>(this.base(admin) + '/tickets/' + id + '/mensajes',
      { params: before ? { antesDe: before } : {} });
  }
  create(body: FormData) { return this.http.post<Destination>(this.base(false) + '/tickets', body); }
  send(admin: boolean, id: string, body: FormData) {
    return this.http.post<Destination>(this.base(admin) + '/tickets/' + id + '/mensajes', body);
  }
  read(admin: boolean, id: string) {
    return this.http.post<Destination>(this.base(admin) + '/tickets/' + id + '/leido', {});
  }
  patch(id: string, body: TicketPatch) {
    return this.http.patch<Destination>(this.base(true) + '/tickets/' + id, body);
  }
  action(id: string, action: 'confirmar' | 'reabrir' | 'calificar', body: object = {}) {
    return this.http.post<Destination>(this.base(false) + '/tickets/' + id + '/' + action, body);
  }
  attachment(url: string) { return this.http.get(url, { responseType: 'blob' }); }
}

