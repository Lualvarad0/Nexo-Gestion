import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

@Component({
  selector: 'nx-whatsapp-consent',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    :host{display:block;margin:12px 0}
    .ask{display:flex;align-items:center;flex-wrap:wrap;gap:10px;padding:14px 16px;border:1px solid #dce5f4;background:#f7faff;border-radius:14px;font-size:14px}
    .ask div{flex:1 1 245px}
    small{display:block;color:#57657d;margin-top:3px}
    .ask button{min-height:42px}
  `],
  template: `
    <section class="ask" aria-live="polite">
      @if(result(); as text){<div>{{text}}</div>}
      @else {
        <div><strong>¿El cliente acepta recibir avisos por WhatsApp?</strong>
          <small>El cliente no aceptó avisos por WhatsApp. Este aviso queda para envío manual.</small>
          @if(error()){<small role="alert">{{error()}}</small>}
        </div>
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="answer(true)">Sí, acepta</button>
        <button type="button" class="btn btn-secondary" [disabled]="busy()" (click)="answer(false)">No</button>
      }
    </section>`
})
export class WhatsAppConsent {
  private readonly http = inject(HttpClient);
  readonly customerId = input.required<string>();
  readonly orderId = input<string>();
  readonly visitId = input<string>();
  readonly saved = output<boolean>();
  readonly busy = signal(false);
  readonly result = signal('');
  readonly error = signal('');
  async answer(accepted:boolean){
    if(this.busy())return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.http.post('/api/v1/customers/'+this.customerId()+'/whatsapp-consent',
        {accepted,orderId:this.orderId(),visitId:this.visitId()}));
      this.result.set(accepted?'Aceptación registrada para los próximos avisos.':'El cliente no aceptó avisos por WhatsApp.');
      this.saved.emit(accepted);
    } catch(e) {
      this.error.set((e as {error?:{detail?:string}}).error?.detail || 'No pudimos guardar la respuesta. Intenta de nuevo.');
    } finally { this.busy.set(false); }
  }
}
