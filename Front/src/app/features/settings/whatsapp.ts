import { Component, inject, signal, OnDestroy } from '@angular/core';
import { Api } from '../../api/core';

interface State { connected: boolean; phone?: string; qr?: string }

@Component({
  selector: 'nx-whatsapp',
  standalone: true,
  template: `
    <section class="card">
      <header><h2>WhatsApp</h2>
        <strong [class.open]="state()?.connected">{{ state() ? state()?.connected ? 'Conectado' : 'Desconectado' : 'Consultando…' }}</strong>
      </header>
      @if (error()) { <p role="alert">{{ error() }}</p> }
      @if (state()?.connected) {
        <p>Número conectado · +{{ state()?.phone }}</p>
        <button class="btn btn-secondary" [disabled]="busy()" (click)="load('disconnect')">Desconectar</button>
      } @else {
        <p>Vincula el teléfono del taller para enviar avisos de sus órdenes.</p>
        <p class="warning">Conexión no oficial de WhatsApp. WhatsApp podría bloquear este número. Recomendamos usar un número secundario del taller.</p>
        @if (state()?.qr; as qr) {
          <p>En WhatsApp, abre Dispositivos vinculados y selecciona Vincular un dispositivo.</p>
          <img [src]="qr" alt="QR para vincular el teléfono del taller" />
        }
        <button class="btn btn-primary" [disabled]="busy()" (click)="load('connect')">{{ state()?.qr ? 'Renovar QR' : 'Mostrar QR' }}</button>
      }
      <footer>Integración basada en Evolution API</footer>
    </section>
  `,
  styles: [`
    section{max-width:760px;padding:22px;margin:16px 0;font-size:14px}
    header{display:flex;align-items:center;justify-content:space-between;gap:12px}
    h2{font-size:19px;font-weight:650}
    strong{background:#f1f5f9;color:#475569;padding:5px 10px;border-radius:20px;font-size:12px}
    strong.open{background:#ecfdf5;color:#047857}
    p{margin:16px 0}.warning{padding:14px;background:#fffbeb;color:#92400e;border:1px solid #fde68a;border-radius:10px}
    img{width:280px;max-width:100%;margin-bottom:14px}
    footer{font-size:12px;color:#64748b;border-top:1px solid var(--color-line);padding-top:14px;margin-top:18px}
  `],
})
export class WhatsAppSettings implements OnDestroy {
  private api = inject(Api);
  protected state = signal<State|null>(null);
  protected busy = signal(false);
  protected error = signal('');
  private timer = setInterval(() => this.load('state'), 6000);
  constructor() { this.load('state'); }
  ngOnDestroy() { clearInterval(this.timer); }
  protected load(action: string) {
    if (this.busy()) return;
    this.busy.set(true);
    this.api.post<State>('/whatsapp/'+action, {}).subscribe({
      next: s => {
        if (s.connected || action !== 'state' || !this.state()?.qr) this.state.set(s);
        this.error.set(action === 'connect' && !s.connected && !s.qr ? 'QR aún no disponible. Vuelve a intentarlo.' : '');
        this.busy.set(false);
      },
      error: () => { this.error.set('No se pudo consultar WhatsApp. Reintenta en unos segundos.'); this.busy.set(false); },
    });
  }
}
