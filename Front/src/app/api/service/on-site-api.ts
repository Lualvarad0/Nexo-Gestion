import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

export interface SiteAddress { id: string; alias: string; direccion: string; referencia: string | null; latitud: number | null; longitud: number | null; contactoNombre: string | null; contactoTelefono: string | null; esPrincipal: boolean }
export interface OnSiteField { clave: string; etiqueta: string; tipo: 'texto' | 'numero' | 'seleccion'; opciones: string[]; orden: number }
export interface OnSiteType { codigo: string; nombre: string; descripcion: string; icono: string; duracionSugeridaMin: number; campos: OnSiteField[]; manoDeObra: number | null }
export interface OnSiteStock { id: string; nombre: string; precio: number; kit: number; bodega: number; decimales: boolean }

export interface OnSiteResult { ordenId: string; visitaId: string; codigo?: string; whatsapp?: string; reservas?: { nombre: string; cantidad: number; ubicacion: string }[] }
export interface OnSiteWork {
  clienteId: string;
  direccion: string;
  tipoTrabajo: string;
  fecha: string;
  hora: string;
  duracionMinutos: number;
  tecnicoId: string;
  descripcion: string;
  contacto: string;
  telefono: string;
  valorEstimado: number | null;
  materiales?: { articuloId: string; cantidad: number }[];
  guardarDireccion?: string; latitud?: number; longitud?: number;
  abono?: number; datosTrabajo?: Record<string, string>; confirmarWhatsapp?: boolean; recordatorio?: boolean;
}

@Injectable({ providedIn: 'root' })
export class OnSiteApi {
  private readonly http = inject(HttpClient);

  availability(params: { tecnicoId: string; fecha: string; duracionMin: number }) {
    return this.http.get<{ ocupado: { inicio: string; fin: string; cliente: string }[]; horasLibres: string[] }>(
      '/api/visitas/disponibilidad', { params });
  }

  types() {
    return this.http.get<{ tipo: OnSiteType; materiales: { articuloId: string; cantidad: number }[] }[]>('/api/servicio/en-sitio/tipos');
  }

  addresses(id: string) { return this.http.get<SiteAddress[]>('/api/clientes/' + id + '/direcciones'); }

  materials(q: string, tecnicoId: string) {
    return this.http.get<OnSiteStock[]>('/api/servicio/en-sitio/materiales', { params: tecnicoId ? { q, tecnicoId } : { q } });
  }

  create(work: OnSiteWork) {
    return this.http.post<OnSiteResult>('/api/servicio/en-sitio', work);
  }
}
