import { DatePipe } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { Component, HostListener, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { PlatformBrand } from '../../core/platform-brand';
import { orderMoney } from './order-format';
import type { QuoteVersion } from '../../interfaces/service/service-order-contracts';

interface CustomerQuote { brandSlug?: string; cancelled?: boolean; company: string; code: string; stage: number; equipment: string; promised: string|null; phone: string|null; quote: QuoteVersion|null; notes: string[] }

@Component({
  selector: 'nx-public-quote',
  imports: [DatePipe],
  styles: [`
    ol{display:flex;flex-wrap:wrap;gap:6px;margin:18px 0}
    li{background:#f1f5f9;color:#475569;font-size:13px;border-radius:8px;padding:8px}
    .past{color:#047857;background:#ecfdf5}li[aria-current]{background:#2563eb;color:white}
    h1{margin:20px 0 10px}
  `],
  template: `
    <main class="card mx-auto my-8 max-w-2xl p-6">
      @if (data(); as view) {
        @if (view.brandSlug) { <img [src]="'/api/v1/settings/brand/' + view.brandSlug" width="56" height="56" alt="Logo del taller"> }
        <p class="muted">{{ view.company }} · {{ view.code }}</p>
        <h2 class="mt-2 text-xl font-semibold">{{ view.equipment }}</h2>
        @if (!view.cancelled) { <ol aria-label="Etapas">
          @for (label of steps; track label; let i = $index) {
            <li [class.past]="i < view.stage" [attr.aria-current]="i === view.stage ? 'step' : null">{{ i < view.stage ? '✓' : i+1 }} {{ label }}</li>
          }
        </ol> }
        @if (number === 'visita' && view.stage === 3) {
          <button class="btn btn-primary" (click)="download(view.code)" [disabled]="busy()">Descargar informe PDF</button>
          @if (downloadError()) { <p role="alert">{{ downloadError() }}</p> }
        }
        @if (view.promised) { <p>Fecha prometida · {{ view.promised | date:'longDate' }}</p> }
        @if (view.phone) { <a class="btn btn-secondary my-3" [href]="'tel:+'+view.phone">Llamar al taller · +{{ view.phone }}</a> }
        @if (view.quote; as q) {
        <h1 class="text-xl font-semibold">Presupuesto #{{ q.number }}</h1>
        <p>{{ q.proposal }}</p>
        @for (note of view.notes; track $index) { <p class="my-2">{{ note }}</p> }
        @for (line of q.lines; track $index) {
          <p class="flex justify-between gap-3 py-2"><span>{{ line.quantity }} × {{ line.description }}</span><strong>{{ money(line.amount) }}</strong></p>
        }
        <p>Subtotal {{ money(q.totals.subtotal) }} · IVA {{ q.totals.rate }} % · {{ money(q.totals.tax) }}</p>
        <p class="my-3 font-semibold">Total {{ money(q.totals.total) }} · Saldo {{ money(q.totals.balance) }}</p>
        @if (q.state === 'Enviado') {
          <button class="btn btn-primary" [disabled]="busy()" (click)="request(true)">Aprobar</button>
          <button class="btn btn-secondary" [disabled]="busy()" (click)="request(false)">Rechazar</button>
        } @else { <p role="status">{{ q.state }}</p> }
        } @else if (number !== 'visita') { <p>El taller aún no ha enviado el presupuesto.</p> }
      } @else if (busy()) { <p>{{ number === 'visita' ? 'Cargando visita…' : 'Cargando presupuesto…' }}</p> }
      @if (error()) { <p role="alert">{{ error() }}</p> }
      @if (brand.value().showDeveloper) { <p class="small muted mt-6">{{ brand.value().name }} · Desarrollado por <a href="https://www.alvarado-dev.com/" target="_blank" rel="noopener noreferrer">Cornerstone Develop</a></p> }
    </main>
  `,
})
export class PublicQuote {
  protected readonly steps = location.pathname.endsWith('/seguimiento/visita') ? ['Programada','En camino','En sitio','Finalizada'] : ['Recibido','Diagnóstico','Aprobación','Reparación','Listo','Entregado'];
  protected readonly number = inject(ActivatedRoute).snapshot.paramMap.get('numero');
  protected readonly money = orderMoney;
  protected readonly brand = inject(PlatformBrand);
  private readonly http = inject(HttpClient);
  protected readonly busy = signal(false);
  protected readonly data = signal<CustomerQuote | null>(null);
  protected readonly error = signal('');
  private readonly token = location.hash.slice(1);
  @HostListener('window:hashchange')
  protected reloadQuote(): void { location.reload(); }

  protected readonly downloadError = signal('');
  protected download(code: string) {
    this.busy.set(true);
    this.downloadError.set('');
    this.http.get('/api/visitas/seguimiento/informe', { headers: { 'X-Quote-Token': this.token }, responseType: 'blob' }).subscribe({
      next: blob => {
        this.busy.set(false);
        const file = document.createElement('a');
        file.href = URL.createObjectURL(blob);
        file.download = code + '-informe.pdf';
        file.click();
        setTimeout(() => URL.revokeObjectURL(file.href), 30000);
      },
      error: () => { this.busy.set(false); this.downloadError.set('No pudimos descargar el informe. Solicita un nuevo enlace.'); }
    });
  }
  constructor() { this.request(); }
  protected request(approved?: boolean): void {
    const headers = { 'X-Quote-Token': this.token };
    const path = '/api/servicio/presupuesto';
    this.busy.set(true);
    this.error.set('');
    const response = approved === undefined ? this.http.get<CustomerQuote>(this.number === 'visita' ? '/api/visitas/seguimiento' : this.number ? path + "/" + encodeURIComponent(this.number) : path, { headers }) :
      this.http.post<CustomerQuote>(path, { approved }, { headers });
    response.subscribe({
      next: value => { this.data.set(value); this.busy.set(false); },
      error: () => { this.busy.set(false); this.error.set(this.number === 'visita' ? 'El enlace de seguimiento no está disponible o ha caducado.' : 'El enlace ya no está disponible o el presupuesto cambió.'); },
    });
  }
}
