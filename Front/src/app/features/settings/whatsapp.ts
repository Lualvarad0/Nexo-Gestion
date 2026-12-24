import { FormsModule } from '@angular/forms';
import { Component, inject, signal, OnDestroy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';

interface State { connected: boolean; phone?: string; qr?: string }

@Component({
  selector: 'nx-whatsapp',
  standalone: true, imports: [FormsModule, RouterLink],
  template: `
    <section class="card">
      <header><h2>WhatsApp</h2>
        <strong [class.open]="state()?.connected">{{ !included ? 'No incluido en tu plan' : state() ? state()?.connected ? 'Conectado' : 'Desconectado' : 'Consultando…' }}</strong>
      </header>
      @if (error()) { <p role="alert">{{ error() }}</p> }
      @if (!included) {
        <p>Los avisos automáticos por WhatsApp vienen en un plan mayor. Mientras tanto puedes enviar cada aviso tú con un toque, desde la orden.</p>
        <a class="btn btn-primary" routerLink="/app/configuracion/plan">Mejorar mi plan</a>
      } @else if (state()?.connected) {
        <p>Número conectado · +{{ state()?.phone }}</p>
        <button class="btn btn-secondary" [disabled]="busy()" (click)="load('disconnect')">Desconectar</button>
      } @else {
        <p>Vincula el teléfono del taller para enviar avisos de sus órdenes.</p>
        <p class="warning">Conexión no oficial de WhatsApp. WhatsApp podría bloquear este número. Recomendamos usar un número secundario del taller.</p>
        @if (state()?.qr; as qr) {
          <p>En WhatsApp, abre Dispositivos vinculados y selecciona Vincular un dispositivo.</p>
          <img [src]="qr" alt="QR para vincular el teléfono del taller" />
          <p>El QR se renueva mientras esta pestaña esté visible.</p>
        }
        <button class="btn btn-primary" [disabled]="busy()" (click)="load('connect')">{{ state()?.qr ? 'Renovar QR' : 'Mostrar QR' }}</button>
      }
      <footer>Integración basada en Evolution API</footer>
    </section>
    <section class="card">
      <h2>Avisos de las órdenes</h2>
      <p>Solo mensajes de servicio. Incluye {{ required }} en cada aviso. Variables disponibles · {{ variables }}</p>
      @for (key of keys; track key) {
        <label>{{ key }}<textarea class="input" rows="2" maxlength="600" [(ngModel)]="templates[key]"></textarea></label>
      }
      <button class="btn btn-primary" (click)="save()">Guardar plantillas</button>
      <p role="status">{{ feedback() }}</p>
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
    label{display:block;font-weight:600;margin-bottom:14px}textarea.input{height:auto;width:100%;font-weight:400;margin-top:5px}
    footer{font-size:12px;color:#64748b;border-top:1px solid var(--color-line);padding-top:14px;margin-top:18px}
  `],
})
export class WhatsAppSettings implements OnDestroy {
  private api = inject(Api);
  protected readonly included = inject(AuthStore).includes('WhatsApp');
  protected state = signal<State|null>(null);
  protected busy = signal(false);
  protected error = signal('');
  private qrSince = 0;
  private timer = setInterval(() => {
    if (!document.hidden) this.load(this.state()?.qr && Date.now() - this.qrSince > 18000 ? 'connect' : 'state');
  }, 6000);
  protected variables = '{cliente}, {equipo}, {orden}, {total}, {enlace}, {empresa}';
  protected required = '{orden} y {enlace}';
  protected templates: Record<string,string> = {};
  protected keys: string[] = [];
  protected feedback = signal('');
  constructor() { this.load('state'); this.save(true); }
  protected save(first = false) {
    this.api.post<Record<string,string>>('/whatsapp/templates',first ? {} : this.templates).subscribe({
      next: t => { this.templates = t; this.keys = Object.keys(t); this.feedback.set(first ? 'Plantillas actuales' : 'Cambios guardados'); },
      error: () => this.feedback.set('Revisa las variables. Incluye orden y enlace, sin enlaces externos.'),
    });
  }
  ngOnDestroy() { clearInterval(this.timer); }
  protected load(action: string) {
    if (this.busy()) return;
    this.busy.set(true);
    this.api.post<State>('/whatsapp/'+action, {}).subscribe({
      next: s => {
        if (s.qr && action === 'connect') this.qrSince = Date.now();
        if (s.connected || action !== 'state' || !this.state()?.qr) this.state.set(s);
        this.error.set(action === 'connect' && !s.connected && !s.qr ? 'QR aún no disponible. Vuelve a intentarlo.' : '');
        this.busy.set(false);
      },
      error: () => { this.error.set('No se pudo consultar WhatsApp. Reintenta en unos segundos.'); this.busy.set(false); },
    });
  }
}
