import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { AuthStore } from '../../core/auth/auth-store';

export type IntakeFieldKind = 'Texto' | 'Seleccion' | 'Secreto' | 'Numero' | 'Fecha';
export type IntakeFieldFormat = 'Mac' | 'Ipv4' | 'Imei';
export type IntakePower = 'Si' | 'No' | 'NoProbado';
export type IntakePriority = 'Normal' | 'Urgente';
export type ReceiptFormat = 'a5' | 'a4' | 'ticket80';

export const RECEIPT_FORMATS: { value: ReceiptFormat; label: string }[] = [
  { value: 'a5', label: 'A5 (media hoja)' },
  { value: 'a4', label: 'A4' },
  { value: 'ticket80', label: 'Ticket 80 mm' },
];

export interface IntakeField {
  clave: string;
  etiqueta: string;
  tipo: IntakeFieldKind;
  formato: IntakeFieldFormat | null;
  opciones: string[];
  placeholder: string | null;
  ayuda: string | null;
  obligatorio: boolean;
}

export interface IntakeType {
  id: string;
  codigo: string;
  nombre: string;
  icono: string;
  marcasSugeridas: string[];
  accesorios: string[];
  danos: string[];
  problemasFrecuentes: string[];
  placeholderModelo: string | null;
  campos: IntakeField[];
}

export interface IntakeCatalog {
  tipos: IntakeType[];
  diasEntregaPorDefecto: number;
  formatoComprobante?: ReceiptFormat;
  abonoSugerido?: number;
  hoy: string;
  tecnicos: { id: string; name: string }[];
  formasPago: string[];
}

export interface IntakeCustomer {
  id: string;
  nombre: string;
  identificacion: string;
  telefono: string | null;
  enTaller: number;
}

export interface IntakeHistory {
  ingresos: number;
  ultimaOrden: { codigo: string; trabajo: string; fecha: string } | null;
  garantiaVigenteHasta: string | null;
}

export interface IntakeCreated {
  id: string;
  codigo: string;
  comprobanteUrl: string;
  seguimientoUrl: string;
}

interface Problem { detail?: string; errors?: Record<string, string[]> }

export class IntakeError extends Error {
  constructor(readonly status: number, readonly problem: Problem) {
    super(problem.detail ?? 'No pudimos registrar el equipo. Puedes volver a intentarlo.');
  }
}

@Injectable({ providedIn: 'root' })
export class IntakeApi {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthStore);
  private readonly base = '/api/servicio';

  catalog() { return this.http.get<IntakeCatalog>(this.base + '/tipos-equipo'); }
  next() { return this.http.get<{ codigo: string }>(this.base + '/ordenes/siguiente-codigo'); }
  clients(q: string) { return this.http.get<IntakeCustomer[]>(this.base + '/recepcion/clientes', { params: { q } }); }
  client(id: string) { return this.http.get<IntakeCustomer[]>(this.base + '/recepcion/clientes', { params: { id } }); }
  newClient(form: { nombre: string; identificacion: string; telefono: string }) {
    return this.http.post<IntakeCustomer>(this.base + '/recepcion/clientes', form);
  }
  history(serie: string) {
    return this.http.get<IntakeHistory>(this.base + '/equipos/historial-rapido', { params: { serie } });
  }
  receipt(id: string, formato: ReceiptFormat) {
    return this.http.get(`${this.base}/ordenes/${id}/comprobante`, { params: { formato }, responseType: 'blob' });
  }
  share(id: string) {
    return this.http.post<{ url: string }>(`${this.base}/ordenes/${id}/enviar-comprobante`, { canal: 'whatsapp' });
  }
  photo(id: string, file: string) {
    return this.http.get(`${this.base}/ordenes/${id}/archivos/${file}`, { responseType: 'blob' });
  }
  secrets(id: string) {
    return this.http.get<Record<string, string>>(`${this.base}/ordenes/${id}/secretos`);
  }

  async create(body: FormData, progress: (percent: number) => void): Promise<IntakeCreated> {
    const session = this.auth.sessionRevision();
    if (this.auth.tokenExpired() && !await this.auth.refresh()) throw new IntakeError(401, { detail: 'Tu sesión terminó.' });
    try {
      return await this.upload(body, progress);
    } catch (error) {
      if (!(error instanceof IntakeError) || error.status !== 401 || session !== this.auth.sessionRevision() ||
        !await this.auth.refresh()) throw error;
      return this.upload(body, progress);
    }
  }

  private upload(body: FormData, progress: (percent: number) => void): Promise<IntakeCreated> {
    return new Promise((resolve, reject) => {
      const request = new XMLHttpRequest();
      request.open('POST', this.base + '/ordenes/recepcion');
      request.responseType = 'json';
      const token = this.auth.token();
      if (token) request.setRequestHeader('Authorization', 'Bearer ' + token);
      request.upload.onprogress = event => {
        if (event.lengthComputable) progress(Math.round(event.loaded * 100 / event.total));
      };
      request.onload = () => request.status >= 200 && request.status < 300 && request.response?.id
        ? resolve(request.response as IntakeCreated)
        : reject(new IntakeError(request.status, request.response ?? {}));
      request.onerror = () => reject(new IntakeError(0, { detail: 'Se interrumpió la conexión. El formulario conserva los datos.' }));
      request.send(body);
    });
  }
}

