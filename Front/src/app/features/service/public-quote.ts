import { Component, HostListener, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { CurrencyPipe } from '@angular/common';
import type { QuoteVersion } from '../../interfaces/service/service-order-contracts';

interface CustomerQuote { company: string; code: string; quote: QuoteVersion; notes: string[] }

@Component({
  selector: 'nx-public-quote',
  imports: [CurrencyPipe],
  template: `
    <main class="card mx-auto my-8 max-w-2xl p-6">
      @if (data(); as view) {
        @let q = view.quote;
        <p class="muted">{{ view.company }} · {{ view.code }}</p>
        <h1 class="text-xl font-semibold">Presupuesto #{{ q.number }}</h1>
        <p>{{ q.proposal }}</p>
        @for (note of view.notes; track $index) { <p class="my-2">{{ note }}</p> }
        @for (line of q.lines; track $index) {
          <p class="flex justify-between gap-3 py-2"><span>{{ line.quantity }} × {{ line.description }}</span><strong>{{ line.amount | currency:'USD':'symbol':'1.2-2' }}</strong></p>
        }
        <p>Subtotal {{ q.totals.subtotal | currency }} · IVA {{ q.totals.rate }} % · {{ q.totals.tax | currency }}</p>
        <p class="my-3 font-semibold">Total {{ q.totals.total | currency }} · Saldo {{ q.totals.balance | currency }}</p>
        @if (q.state === 'Enviado') {
          <button class="btn btn-primary" [disabled]="busy()" (click)="request(true)">Aprobar</button>
          <button class="btn btn-secondary" [disabled]="busy()" (click)="request(false)">Rechazar</button>
        } @else { <p role="status">{{ q.state }}</p> }
      } @else if (busy()) { <p>Cargando presupuesto…</p> }
      @if (error()) { <p role="alert">{{ error() }}</p> }
    </main>
  `,
})
export class PublicQuote {
  private readonly http = inject(HttpClient);
  protected readonly busy = signal(false);
  protected readonly data = signal<CustomerQuote | null>(null);
  protected readonly error = signal('');
  private readonly token = location.hash.slice(1);
  @HostListener('window:hashchange')
  protected reloadQuote(): void { location.reload(); }

  constructor() { this.request(); }
  protected request(approved?: boolean): void {
    const headers = { 'X-Quote-Token': this.token };
    const path = '/api/servicio/presupuesto';
    this.busy.set(true);
    this.error.set('');
    const response = approved === undefined ? this.http.get<CustomerQuote>(path, { headers }) :
      this.http.post<CustomerQuote>(path, { approved }, { headers });
    response.subscribe({
      next: value => { this.data.set(value); this.busy.set(false); },
      error: () => { this.busy.set(false); this.error.set('El enlace ya no está disponible o el presupuesto cambió.'); },
    });
  }
}
