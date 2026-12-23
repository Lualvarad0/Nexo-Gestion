import { CurrencyPipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';

interface Cash {
  branches: { id: string; name: string }[];
  sessions: { branchId: string; branch: string; cashier: string; opens: string; expectedCash: number }[];
  methods: { name: string; total: number; count: number }[];
  total: number;
  count: number;
  expenses: number;
}

const API = '/api/inicio/propietario/caja';

@Component({
  selector: 'nx-owner-cash',
  imports: [CurrencyPipe, FormsModule, RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-labelledby="owner-cash-title">
      <header>
        <span class="symbol" data-tone="green"><svg [lucideIcon]="icons.receipt" aria-hidden="true"></svg></span>
        <h2 id="owner-cash-title">{{ editing ? 'Arqueo de caja' : 'Caja de hoy' }}</h2>
        @if (editing) { <a routerLink="/app/inicio" [queryParams]="{ sucursalId: selectedBranch() || null }">Volver al inicio</a> }
        @else { <a routerLink="/app/inicio/arqueo" [queryParams]="{ sucursalId: branch() || null }">Arqueo</a> }
      </header>
      @if (data.hasValue()) {
        @let cash = data.value();
        <div class="cash-content">
          @if (cash.sessions.length) {
            <p><strong class="total">{{ cash.total | currency:'USD' }}</strong> en {{ cash.count }} {{ cash.count === 1 ? 'cobro' : 'cobros' }}</p>
            @if (cash.total > 0) {
              <div class="distribution" aria-hidden="true">
                @for (method of cash.methods; track method.name; let i = $index) {
                  <span [style.width.%]="100 * method.total / cash.total" [style.background]="colors[i]"></span>
                }
              </div>
            }
            <ul>
              @for (method of cash.methods; track method.name; let i = $index) {
                <li><span><i [style.background]="colors[i]"></i>{{ method.name }}</span><strong>{{ method.total | currency:'USD' }}</strong></li>
              }
              <li class="expense"><span>Gastos de caja</span><strong>{{ cash.expenses | currency:'USD' }}</strong></li>
            </ul>
            @for (session of cash.sessions; track session.branchId) {
              <p class="small muted">{{ cash.sessions.length > 1 ? session.branch + ' · ' : '' }}abierta {{ session.opens }} · {{ session.cashier }}</p>
            }
          } @else {
            <p>La caja no está abierta</p>
          }
          @if (editing && canEdit()) {
            <label for="cash-branch">Sucursal</label>
            <select id="cash-branch" class="input" [ngModel]="selectedBranch()" (ngModelChange)="selectBranch($event)">
              @for (item of cash.branches; track item.id) { <option [value]="item.id">{{ item.name }}</option> }
            </select>
            @if (selectedBranch()) {
              @if (active(); as session) {
                <p>Efectivo esperado: <strong>{{ session.expectedCash | currency:'USD' }}</strong></p>
                <form (ngSubmit)="save('gastos', expense.value, reason.value)">
                  <label for="cash-expense">Importe del gasto</label>
                  <input #expense id="cash-expense" class="input" type="number" min="0.01" step="0.01" required />
                  <label for="cash-reason">Motivo</label>
                  <input #reason id="cash-reason" class="input" maxlength="250" required />
                  <button class="btn btn-secondary" type="submit" [disabled]="busy()">Registrar gasto</button>
                </form>
                <form (ngSubmit)="save('arqueo', counted.value)">
                  <label for="cash-counted">Efectivo contado</label>
                  <input #counted id="cash-counted" class="input" type="number" min="0" step="0.01" required />
                  <button class="btn btn-secondary" type="submit" [disabled]="busy()">Cerrar caja</button>
                </form>
              } @else {
                <form (ngSubmit)="save('apertura', opening.value)">
                  <label for="cash-opening">Efectivo inicial</label>
                  <input #opening id="cash-opening" class="input" type="number" min="0" step="0.01" required />
                  <button class="btn btn-secondary" type="submit" [disabled]="busy()">Abrir caja</button>
                </form>
              }
            }
            @if (notice()) { <p role="status">{{ notice() }}</p> }
            @if (error()) { <p role="alert" class="expense">{{ error() }}</p> }
          }
        </div>
      } @else if (data.isLoading()) {
        <p class="cash-content" role="status">Cargando caja…</p>
      } @else if (data.error()) {
        <p class="cash-content" role="alert">No pudimos cargar la caja.
          <button class="btn btn-secondary btn-sm" type="button" (click)="data.reload()">Reintentar</button>
        </p>
      }
    </section>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    section { height: 100%; border-radius: 12px; }
    header { display: flex; align-items: center; gap: 8px; padding: 12px 16px; border-bottom: 1px solid var(--color-line); }
    h2 { margin: 0; font-size: 15px; font-weight: 600; }
    header a { margin-inline-start: auto; font-size: 13px; }
    .symbol { display: grid; place-items: center; width: 30px; height: 30px; border-radius: 8px; background: var(--tone-bg); color: var(--tone-solid); }
    .symbol svg { width: 16px; height: 16px; }
    .cash-content { padding: 12px 16px; }
    .total { font-size: 25px; }
    ul { padding: 0; list-style: none; }
    li { display: flex; justify-content: space-between; gap: 8px; padding-block: 5px; }
    li i { display: inline-block; width: 8px; height: 8px; margin-inline-end: 6px; border-radius: 2px; }
    .distribution { display: flex; height: 9px; border-radius: 5px; overflow: hidden; }
    .expense { color: #be123c; }
    form { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; margin-block: 12px; }
    form input { width: 9rem; }
  `,
})
export class OwnerCashPanel {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthStore);
  private readonly route = inject(ActivatedRoute);
  readonly branch = input('');
  readonly sucursalId = input<string>();
  protected readonly icons = ICONS;
  protected readonly colors = ['#059669', '#2563eb', '#7c3aed', '#64748b'];
  protected readonly editing = this.route.snapshot.data['cashRegister'] === true;
  protected readonly canEdit = computed(() => this.auth.can('Sales', 'Edit'));
  private readonly choice = signal<string | null>(null);
  protected readonly notice = signal('');
  protected readonly error = signal('');
  protected readonly busy = signal(false);
  protected readonly data = rxResource({
    params: () => ({ company: this.auth.workspace()?.id, branch: this.editing ? '' : this.branch() }),
    stream: ({ params }) => this.http.get<Cash>(API, { params: params.branch ? { sucursalId: params.branch } : {} }),
  });
  protected readonly selectedBranch = computed(() => this.choice() || this.branch() || this.sucursalId() ||
    (this.data.hasValue() ? this.data.value().branches[0]?.id ?? '' : ''));
  protected readonly active = computed(() => this.data.hasValue()
    ? this.data.value().sessions.find(s => s.branchId === this.selectedBranch()) : undefined);

  protected selectBranch(branch: string): void {
    this.choice.set(branch);
    this.notice.set('');
    this.error.set('');
  }

  protected async save(action: 'apertura' | 'gastos' | 'arqueo', raw: string, reason?: string): Promise<void> {
    if (this.busy() || raw.trim() === '') return;
    this.busy.set(true);
    this.notice.set('');
    this.error.set('');
    try {
      await firstValueFrom(this.http.post<void>(API + '/' + action, { branchId: this.selectedBranch(), amount: Number(raw), reason }));
      this.notice.set({ apertura: 'Caja abierta.', gastos: 'Gasto registrado.', arqueo: 'Arqueo guardado y caja cerrada.' }[action]);
      this.data.reload();
    } catch (error) {
      this.error.set(error instanceof HttpErrorResponse && typeof error.error?.detail === 'string'
        ? error.error.detail : 'No pudimos guardar el movimiento.');
    } finally {
      this.busy.set(false);
    }
  }
}
