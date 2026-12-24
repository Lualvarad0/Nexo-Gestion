import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output, resource, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthApi } from '../../api/auth';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { SettingsApi } from './settings/settings-data';

/** Entrada al modo soporte. Si ya hay una sesión abierta, ofrece volver a ella en lugar de abrir otra. */
@Component({
  selector: 'nx-support-access',
  imports: [FormsModule, LucideDynamicIcon, Modal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `.reasons{display:flex;flex-wrap:wrap;gap:6px}.reasons button{min-height:30px;border:1px solid var(--color-line);border-radius:20px;background:var(--color-surface);padding:3px 12px;font-size:12px;cursor:pointer}.reasons button:hover{border-color:var(--color-brand)}`,
  template: `
    @if (status.value()?.open; as open) {
      <nx-modal title="Ya tienes una sesión de soporte abierta" [subtitle]="open.companyName" (closed)="closed.emit()">
        <p>Entraste a las {{ time(open.startedAt) }} por «{{ open.reason }}»{{ open.ticket ? ' · ' + open.ticket : '' }}. Vuelve a ella o ciérrala antes de entrar a otra empresa.</p>
        @if (error(); as e) { <p class="field-error" role="alert">{{ e }}</p> }
        <ng-container footer>
          <button type="button" class="btn btn-secondary" [disabled]="busy()" (click)="closed.emit()">Cancelar</button>
          <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="resume()">Volver a {{ open.companyName }}</button>
        </ng-container>
      </nx-modal>
    } @else if (!status.isLoading()) {
      <nx-modal title="Entrar como soporte" [subtitle]="name()" (closed)="closed.emit()">
        <div class="alert alert-info">
          <svg [lucideIcon]="icons.lock" aria-hidden="true"></svg>
          <div>Entras en modo <b>solo lectura</b> durante <b>{{ length() }}</b>. Queda registrado en Auditoría{{ notifies() ? ' y el propietario recibe un aviso' : '' }}. Tu sesión de superadministrador sigue abierta.</div>
        </div>
        <div class="form-grid">
          <div class="field full">
            <label for="support-reason">Motivo <span class="req">*</span></label>
            @if (reasons().length) {
              <div class="reasons" role="group" aria-label="Sugerencias">
                @for (r of reasons(); track r) { <button type="button" (click)="reasonText.set(r)">{{ r }}</button> }
              </div>
            }
            <textarea id="support-reason" class="input" maxlength="500" placeholder="Ej.: no se descuenta stock al facturar" [(ngModel)]="reasonText" [attr.aria-invalid]="!!error()"></textarea>
            @if (error(); as e) { <span class="field-error" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg>{{ e }}</span> }
          </div>
          <div class="field"><label for="support-ticket">Ticket de soporte</label><input id="support-ticket" class="input" maxlength="40" placeholder="#0000" [(ngModel)]="ticketText" /></div>
          <div class="field"><label for="support-mode">Ver como</label>
            <select id="support-mode" class="input" [(ngModel)]="ownerView"><option [ngValue]="false">Soporte</option><option [ngValue]="true">Propietario</option></select></div>
        </div>
        <ng-container footer>
          <button type="button" class="btn btn-secondary" [disabled]="busy()" (click)="closed.emit()">Cancelar</button>
          <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="enter()">Entrar como soporte</button>
        </ng-container>
      </nx-modal>
    }
  `,
})
export class SupportAccess {
  private readonly api = inject(AuthApi);
  private readonly auth = inject(AuthStore);
  private readonly settings = inject(SettingsApi);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  readonly separateTab=input(false);
  readonly company = input.required<string>();
  readonly name = input('');
  readonly reason = input('');
  readonly ticket = input('');
  readonly asOwner = input(false);
  /** Pantalla de la empresa que se abre al entrar. */
  readonly route = input('/app/inicio');
  readonly closed = output<void>();

  protected readonly status = resource({ loader: () => this.api.supportStatus() });
  protected readonly minutes = computed(() => (this.status.hasValue() ? this.status.value().durationMinutes : 60));
  protected readonly length = computed(() => (this.minutes() % 60 ? `${this.minutes()} minutos` : this.minutes() === 60 ? '1 hora' : `${this.minutes() / 60} horas`));
  /** Lo que se define en Configuración › Modo soporte. Si no carga, se entra igual. */
  private readonly rules = rxResource({ stream: () => this.settings.values('support') });
  protected readonly reasons = computed(() => (this.rules.hasValue() ? (this.rules.value().data['reasons'] as string[]) : []));
  protected readonly notifies = computed(() => !this.rules.hasValue() || this.rules.value().data['notifyOwner'] !== false);
  protected readonly reasonText = linkedSignal(this.reason);
  protected readonly ticketText = linkedSignal(this.ticket);
  protected readonly ownerView = linkedSignal(this.asOwner);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected time(at: string): string {
    return new Date(at).toLocaleTimeString('es-EC', { hour: '2-digit', minute: '2-digit', hour12: false, timeZone: 'America/Guayaquil' });
  }

  protected async enter(): Promise<void> {
    const reason = this.reasonText().trim();
    if (!reason) { this.error.set('El motivo es obligatorio para acceder.'); return; }
    if(this.separateTab()){
      const tab=window.open('','nexo-support');
      this.busy.set(true);
      try{
        await this.api.startSupport(this.company(),reason,this.ticketText().trim()||null,this.ownerView(),this.auth.token());
        if(tab)tab.location.href=this.route();
        window.dispatchEvent(new Event('support-opened'));
        this.closed.emit();
      }catch{if(tab?.location.href==='about:blank')tab.close();this.status.reload();this.error.set('No se pudo iniciar el acceso. Revisa la sesión activa.')}
      finally{this.busy.set(false)}
      return;
    }
    await this.open(() => this.auth.startSupport(this.company(), reason, this.ticketText().trim() || null, this.ownerView()), this.route());
  }

  protected resume(): Promise<void> {
    if(this.separateTab()){window.open('/app/inicio','nexo-support')?.focus();this.closed.emit();return Promise.resolve()}
    return this.open(() => this.auth.resumeSupport(), '/app/inicio');
  }

  private async open(action: () => Promise<unknown>, route: string): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await action();
      await this.router.navigateByUrl(route);
      this.closed.emit();
    } catch (error) {
      // La abrió otra pestaña o ya terminó: vuelve a preguntar cómo está.
      if (error instanceof ApiError && (error.code === 'support.already_open' || error.code === 'support.none')) this.status.reload();
      else this.error.set((error as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
