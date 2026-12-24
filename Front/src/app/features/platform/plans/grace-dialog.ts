import { ChangeDetectionStrategy, Component, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { PlatformApi } from '../../../api/platform';
import type { BillingState } from '../../../interfaces/platform';
import { Modal } from '../../../shared/modal';
import { Toaster } from '../../../shared/toaster';

/** Cuántas personas de más y por cuántos días al pasar el límite. Vale para todos los planes. */
@Component({
  selector: 'nx-grace-dialog',
  imports: [FormsModule, Modal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './plan-form.css',
  template: `
    <nx-modal title="Gracia al pasar el límite" subtitle="Vale para todos los planes. Al terminar no se puede invitar a nadie más y nadie pierde acceso." (closed)="closed.emit()">
      <div class="r2">
        <label class="f">Usuarios extra<input class="input" type="number" min="0" max="100" [ngModel]="users()" (ngModelChange)="users.set($event)" /><small>0 quita la gracia</small></label>
        <label class="f">Días<input class="input" type="number" min="1" max="90" [ngModel]="days()" (ngModelChange)="days.set($event)" /></label>
      </div>
      @if (error()) { <p class="bad" role="alert">{{ error() }}</p> }
      <ng-container footer>
        <button type="button" class="btn btn-secondary" (click)="closed.emit()">Cancelar</button>
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="save()">Guardar</button>
      </ng-container>
    </nx-modal>
  `,
})
export class GraceDialog {
  private readonly api = inject(PlatformApi);
  private readonly toaster = inject(Toaster);
  readonly billing = input.required<BillingState>();
  readonly closed = output<void>();
  readonly saved = output<void>();
  protected readonly users = linkedSignal<number | null>(() => this.billing().graceUsers);
  protected readonly days = linkedSignal<number | null>(() => this.billing().graceDays);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected async save(): Promise<void> {
    const users = this.users(), days = this.days();
    if (!Number.isInteger(users) || !Number.isInteger(days)) return this.error.set('Escribe números enteros.');
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.setGrace(users!, days!));
      this.toaster.show('Gracia guardada.');
      this.saved.emit();
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
