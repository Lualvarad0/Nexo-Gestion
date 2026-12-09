import type { InvitationPreview } from '../../interfaces/auth';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthApi } from '../../api/auth';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { BrandMark, CompanyLogo } from '../../layout/shared/brand';
import { ICONS } from '../../shared/icons';
import { PasswordInput } from '../../shared/password-input';
import { Loading } from '../../shared/ui';

/** Requisitos de la contraseña, iguales a los que valida la API. */
export const PASSWORD_RULES: { label: string; test: (p: string) => boolean }[] = [
  { label: 'Al menos 10 caracteres', test: (p) => p.length >= 10 },
  { label: 'Una mayúscula', test: (p) => /[A-Z]/.test(p) },
  { label: 'Una minúscula', test: (p) => /[a-z]/.test(p) },
  { label: 'Un número', test: (p) => /[0-9]/.test(p) },
];

@Component({
  selector: 'nx-invitation-page',
  imports: [FormsModule, LucideDynamicIcon, BrandMark, CompanyLogo, Loading, RouterLink, DatePipe, PasswordInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './auth.css',
  template: `
    <div class="auth">
      <section class="auth-form">
        <div class="flex items-center gap-2.5 font-display text-lg font-bold"><nx-brand-mark [size]="32" /> Nexo Gestión</div>

        @if (preview.isLoading()) {
          <nx-loading text="Verificando tu invitación…" />
        } @else if (preview.error(); as e) {
          <div class="mt-8 max-w-[420px]">
            <div class="mb-4 grid size-12 place-items-center rounded-xl bg-err-50 text-err"><svg [lucideIcon]="icons.warning" class="size-6" aria-hidden="true"></svg></div>
            <h1>No pudimos abrir la invitación</h1>
            <p class="muted mt-0 mb-6">{{ asError(e).message }}</p>
            <a class="btn btn-primary" routerLink="/ingresar">Ir a ingresar</a>
          </div>
        } @else if (preview.value(); as p) {
          <div class="max-w-[420px]">
            <div class="mt-8 mb-5 flex items-center gap-3 rounded-[14px] border border-line bg-page p-3">
              <nx-company-logo [initials]="p.logoInitials" [background]="p.logoBackground" />
              <div class="min-w-0">
                <div class="small muted">Te invitaron a</div>
                <b class="block truncate text-[15px]">{{ p.companyName }}</b>
              </div>
              <span class="badge tone-brand ml-auto"><svg [lucideIcon]="icons.shield" aria-hidden="true"></svg>{{ p.roleName }}</span>
            </div>
            <h1 class="mt-0!">{{ p.accountExists ? 'Únete con tu cuenta' : 'Crea tu acceso' }}</h1>
            <p class="muted mt-0 mb-6">
              @if (p.accountExists) {
                Ya tienes una cuenta en Nexo Gestión con este correo. Confirma tu contraseña para sumar {{ p.companyName }} a tus espacios.
              } @else {
                Configura tu contraseña para entrar a {{ p.companyName }}. La invitación vence el {{ p.expiresAt | date: 'dd/MM/yyyy HH:mm' }}.
              }
            </p>
            @if (p.message) {
              <div class="alert alert-info"><svg [lucideIcon]="icons.mail" aria-hidden="true"></svg><div>{{ p.message }}</div></div>
            }
            @if (error(); as e) {
              <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
            }
            <form class="flex flex-col gap-4" (ngSubmit)="accept(p)">
              <div class="field">
                <label for="email">Correo de acceso</label>
                <input id="email" class="input bg-muted!" [value]="p.email" readonly />
              </div>
              @if (!p.accountExists) {
                <div class="field">
                  <label for="name">Nombre completo</label>
                  <input id="name" name="name" class="input" autocomplete="name" [ngModel]="fullName() ?? p.fullName" (ngModelChange)="fullName.set($event)" />
                </div>
              }
              <div class="field">
                <label for="pwd">{{ p.accountExists ? 'Tu contraseña actual' : 'Crea tu contraseña' }}</label>
                <nx-password-input inputId="pwd" name="pwd" required [autocomplete]="p.accountExists ? 'current-password' : 'new-password'"
                  [describedBy]="p.accountExists ? null : 'pwd-rules'" [ngModel]="password()" (ngModelChange)="password.set($event)" />
                @if (!p.accountExists) {
                  <ul id="pwd-rules" class="m-0 mt-1 grid list-none grid-cols-2 gap-1 p-0 text-[12.5px]" aria-label="Requisitos de la contraseña">
                    @for (r of checks(); track r.label) {
                      <li class="flex items-center gap-1.5" [class.text-ok]="r.ok" [class.text-ink-2]="!r.ok">
                        <svg [lucideIcon]="r.ok ? icons.ok : icons.dot" class="size-3.5" aria-hidden="true"></svg>{{ r.label }}
                        <span class="sr-only">{{ r.ok ? '(cumplido)' : '(pendiente)' }}</span>
                      </li>
                    }
                  </ul>
                }
              </div>
              <button class="btn btn-primary w-full" type="submit" [disabled]="busy() || (!p.accountExists && !valid())">
                @if (busy()) {
                  <svg [lucideIcon]="icons.loader" class="animate-spin" aria-hidden="true"></svg> Entrando…
                } @else {
                  {{ p.accountExists ? 'Unirme a ' + p.companyName : 'Crear acceso y entrar' }}
                }
              </button>
              <p class="small muted m-0 text-center">¿Ya configuraste tu contraseña? <a routerLink="/ingresar">Ingresa aquí</a></p>
            </form>
          </div>
        }
      </section>
      <section class="auth-aside" aria-hidden="true">
        <h2 class="m-0 text-3xl leading-tight text-white">Tu equipo, tu inventario y tus clientes en un solo lugar.</h2>
        <ol class="m-0 flex list-none flex-col gap-4 p-0">
          @for (s of steps; track s.title; let i = $index) {
            <li class="flex gap-3">
              <span class="grid size-8 flex-none place-items-center rounded-full bg-white/10 font-semibold text-white">{{ i + 1 }}</span>
              <span><b class="block text-white">{{ s.title }}</b><span class="text-nav-text">{{ s.text }}</span></span>
            </li>
          }
        </ol>
        <p class="m-0 flex items-center gap-2 text-nav-text"><svg [lucideIcon]="icons.lock" class="size-4"></svg>Los datos de tu empresa están aislados de los de otras empresas.</p>
      </section>
    </div>
  `,
})
export class InvitationPage {
  private readonly api = inject(AuthApi);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly steps = [
    { title: 'Crea tu acceso', text: 'Una contraseña segura para entrar desde la computadora o el celular.' },
    { title: 'Configura tu empresa', text: 'Logo, sucursales, bodegas y el precio con tarjeta.' },
    { title: 'Invita a tu equipo', text: 'Cada persona ve solo los módulos de su rol.' },
  ];
  readonly token = input.required<string>();

  protected readonly fullName = signal<string | null>(null);
  protected readonly password = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly checks = computed(() => PASSWORD_RULES.map((r) => ({ label: r.label, ok: r.test(this.password()) })));
  protected readonly valid = computed(() => this.checks().every((c) => c.ok));

  protected readonly preview = rxResource({
    params: () => this.token(),
    stream: ({ params }) => this.api.previewInvitation(params),
  });

  protected asError(e: unknown): ApiError {
    return e as ApiError;
  }

  protected async accept(p: InvitationPreview): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.acceptInvitation(this.token(), this.fullName() ?? p.fullName, this.password());
      await this.router.navigateByUrl('/app');
    } catch (e) {
      const error = e as ApiError;
      this.error.set([error.message, ...(error.errors['password'] ?? [])].join(' '));
    } finally {
      this.busy.set(false);
    }
  }
}
