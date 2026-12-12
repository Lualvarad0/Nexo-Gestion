import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { Api } from '../../api/core';
import { PlatformApi } from '../../api/platform';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';

interface PasswordAccount {
  userId: string;
  fullName: string;
  email: string;
  jobTitle: string | null;
  roleName: string;
  lastAccessAt: string | null;
}

@Component({
  selector: 'nx-platform-password-admin',
  imports: [DatePipe, EmptyState, FormsModule, LoadError, Loading, Modal, PageHeader],
  styleUrls: ['./platform.css', './platform-panels.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Usuarios" subtitle="Cuentas de las empresas y administración de credenciales" [icon]="icons.users" />
    <section class="pt-panel mb-4">
      <div class="card-bd password-toolbar">
        <label class="field"><span>Empresa</span><select class="input" [ngModel]="selectedCompany()" (ngModelChange)="chooseCompany($event)">
          <option value="">Selecciona una empresa</option>
          @for (company of companies.value(); track company.id) { <option [value]="company.id">{{ company.name }} · {{ company.slug }}</option> }
        </select></label>
        <label class="field"><span>Buscar persona</span><input type="search" class="input" placeholder="Nombre, correo o rol"
          [disabled]="!selectedCompany()" [ngModel]="search()" (ngModelChange)="search.set($event)" /></label>
      </div>
    </section>
    @if (companies.error() || accounts.error()) {
      <nx-load-error message="No pudimos cargar las cuentas."><button class="btn btn-secondary" (click)="companies.reload(); accounts.reload()">Reintentar</button></nx-load-error>
    } @else if (companies.isLoading() || accounts.isLoading()) { <nx-loading /> }
    @else if (!selectedCompany()) {
      <nx-empty [icon]="icons.building" title="Selecciona una empresa" />
    } @else if (!visible().length) {
      <nx-empty [icon]="icons.key" title="Sin cuentas disponibles" text="Solo se muestran colaboradores operativos activos de una sola empresa." />
    } @else {
      <div class="password-grid" aria-label="Cuentas disponibles">
        @for (account of visible(); track account.userId) {
          <article class="pt-panel password-account">
            <header><span class="pt-ico">{{ initials(account.fullName) }}</span><div><h2>{{ account.fullName }}</h2><small>{{ account.email }}</small></div></header>
            <dl><div><dt>Rol</dt><dd>{{ account.roleName }}</dd></div>
              <div><dt>Último acceso</dt><dd>{{ (account.lastAccessAt | date:'dd/MM/yyyy HH:mm') ?? 'Sin registro' }}</dd></div></dl>
            <button class="btn btn-secondary" (click)="open(account)" [attr.aria-label]="'Restablecer contraseña de ' + account.fullName">Restablecer contraseña</button>
          </article>
        }
      </div>
    }
    @if (target(); as account) {
      <nx-modal title="Restablecer contraseña" [subtitle]="account.fullName + ' · ' + account.email" (closed)="close()">
        <p>Se cerrarán todas las sesiones de esta cuenta. La persona deberá usar la nueva contraseña para volver a entrar.</p>
        <label class="field mb-3"><span>Nueva contraseña</span><input class="input" type="password" autocomplete="new-password" maxlength="128" [(ngModel)]="password" /></label>
        <label class="field mb-3"><span>Repetir contraseña</span><input class="input" type="password" autocomplete="new-password" maxlength="128" [(ngModel)]="confirmation" />
          @if (confirmation && password !== confirmation) { <small class="text-err">Las contraseñas no coinciden.</small> }
        </label>
        <label class="field"><span>Motivo del cambio</span><textarea class="input" maxlength="300" [(ngModel)]="reason"></textarea></label>
        @if (error()) { <p class="text-err" role="alert">{{ error() }}</p> }
        <ng-container footer>
          <button class="btn btn-secondary" [disabled]="busy()" (click)="close()">Cancelar</button>
          <button class="btn btn-danger" [disabled]="busy() || password.length < 8 || password !== confirmation || reason.trim().length < 8" (click)="reset(account)">
            {{ busy() ? 'Guardando…' : 'Restablecer contraseña' }}
          </button>
        </ng-container>
      </nx-modal>
    }
  `,
  styles: [`
    .password-toolbar, .password-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 245px), 1fr)); gap: 12px; }
    .password-account { padding: 14px; overflow-wrap: anywhere; }
    .password-account header { display: flex; align-items: flex-start; gap: 10px; }
    .password-account h2 { margin: 0; font-size: 16px; }
    .password-account dl { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .password-account dd { margin: 0; font-weight: 600; }
    .password-account dt, .password-account small { color: var(--color-ink-2); }
  `],
})
export class PasswordAdminPage {
  private readonly platform = inject(PlatformApi);
  private readonly api = inject(Api);
  private readonly toaster = inject(Toaster);
  readonly empresa = input<string>();
  readonly cuenta = input<string>();
  protected readonly icons = ICONS;
  protected readonly companies = rxResource({ stream: () => this.platform.companies() });
  protected readonly selectedCompany = linkedSignal(() => this.empresa() ?? '');
  protected readonly accounts = rxResource({
    params: () => this.selectedCompany() || undefined,
    stream: ({ params }) => this.api.get<PasswordAccount[]>(`/platform/companies/${params}/team/password-accounts`),
  });
  protected readonly search = linkedSignal(() => this.cuenta() ?? '');
  protected readonly visible = computed(() => {
    const normalize = (value: string) => value.toLowerCase().normalize('NFD').replace(/\p{Diacritic}/gu, '');
    const query = normalize(this.search().trim());
    return (this.accounts.value() ?? []).filter(account =>
      normalize([account.fullName, account.email, account.roleName, account.jobTitle].join(' ')).includes(query));
  });
  protected readonly target = signal<PasswordAccount | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected password = '';
  protected confirmation = '';
  protected reason = '';

  protected chooseCompany(company: string): void {
    this.search.set('');
    this.selectedCompany.set(company);
  }

  protected initials(name: string): string {
    return name.trim().split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase();
  }

  protected open(account: PasswordAccount): void {
    this.error.set('');
    this.password = this.confirmation = this.reason = '';
    this.target.set(account);
  }

  protected close(): void {
    this.password = this.confirmation = this.reason = '';
    this.target.set(null);
  }

  protected async reset(account: PasswordAccount): Promise<void> {
    if (this.busy() || this.password.length < 8 || this.password !== this.confirmation || this.reason.trim().length < 8) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.api.put<void>(`/platform/companies/${this.selectedCompany()}/team/${account.userId}/password`, {
        password: this.password, reason: this.reason.trim(),
      }));
      this.close();
      this.toaster.show('Contraseña restablecida y sesiones cerradas.');
    } catch (error) {
      this.error.set(apiMessage(error));
    } finally {
      this.busy.set(false);
    }
  }
}
