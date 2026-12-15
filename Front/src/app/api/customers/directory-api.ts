import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { ServiceStatus } from '../../interfaces/service';

export type DirectoryType = 'Natural' | 'Legal';
export type DirectoryFilter = '' | 'total' | 'taller' | 'nuevos' | 'sincontacto' | 'incompletos' | 'sinwhatsapp';
export type DirectoryOrder = 'az' | 'za' | 'servicio' | 'recientes';
export interface DirectoryQuery {
  q: string;
  tipo: string;
  filtro: DirectoryFilter;
  orden: DirectoryOrder;
  pagina: number;
  tamano: number;
}
export interface DirectoryItem {
  incomplete: boolean;
  id: string;
  nombre: string;
  tipo: DirectoryType;
  identificacion: string;
  tipoIdentificacion: 'Cédula' | 'RUC';
  telefono: string | null;
  correo: string | null;
  equiposEnTaller: number;
  ultimoServicio: { estado: ServiceStatus; fecha: string } | null;
  creadoEn: string;
}
export interface DirectorySummary {
  total: number;
  conEquiposEnTaller: number;
  nuevosMes: number;
  sinContacto: number;
}
export interface DirectoryDetail extends Pick<DirectoryItem, 'id' | 'nombre' | 'tipo' | 'identificacion' | 'tipoIdentificacion' | 'telefono' | 'correo' | 'creadoEn'> {
  direccion: string | null;
  notas: string;
  ordenes: number;
  facturado: number;
  equipos: { id: string; codigo: string; equipo: string; estado: ServiceStatus; ingresadoEn: string }[];
}
export interface DirectoryEvent {
  id: string;
  ordenId: string | null;
  tipo: 'cliente' | 'orden' | 'estado' | 'entrega';
  estado: ServiceStatus | null;
  equipo: string | null;
  fecha: string;
}
export interface DirectoryContact {
  nombre: string;
  telefono: string;
  correo: string;
  direccion: string;
}
export interface DirectoryCreate extends DirectoryContact {
  identificacion: string;
  tipo: DirectoryType;
}
export interface DirectoryImportResult {
  filas: { fila: number; nombre: string; identificacion: string; errores: string[] }[];
  validas: number;
  conErrores: number;
  importadas: number;
}
interface DirectoryPage {
  items: DirectoryItem[];
  total: number;
  pagina: number;
  tamano: number;
}

@Injectable({ providedIn: 'root' })
export class DirectoryApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/clientes';

  private params(query: DirectoryQuery) {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) if (value !== '') params = params.set(key, String(value));
    return params;
  }

  list(query: DirectoryQuery) {
    return this.http.get<DirectoryPage>(this.root, { params: this.params(query) });
  }

  summary() { return this.http.get<DirectorySummary>(this.root + '/resumen'); }
  detail(id: string) { return this.http.get<DirectoryDetail>(`${this.root}/${id}`); }
  history(id: string, limit: number) {
    return this.http.get<DirectoryEvent[]>(`${this.root}/${id}/historial`, { params: { limite: limit } });
  }

  create(body: DirectoryCreate) { return this.http.post<string>(this.root, body); }
  edit(id: string, body: Partial<DirectoryContact>) { return this.http.patch<void>(`${this.root}/${id}`, body); }
  notes(id: string, notas: string, anteriores: string) {
    return this.http.put<void>(`${this.root}/${id}/notas`, { notas, anteriores });
  }
  deactivate(id: string) { return this.http.post<void>(`${this.root}/${id}/desactivar`, {}); }

  export(query: DirectoryQuery) {
    return this.http.get(this.root + '/exportar', { params: this.params(query), responseType: 'blob' });
  }

  template() { return this.http.get(this.root + '/importar/plantilla', { responseType: 'blob' }); }

  importFile(file: File, confirm: boolean) {
    const body = new FormData();
    body.set('archivo', file);
    return this.http.post<DirectoryImportResult>(this.root + '/importar/' + (confirm ? 'confirmar' : 'validar'), body);
  }
}

