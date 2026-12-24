import { ResponsiveTable } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, afterRenderEffect, computed, effect, inject, linkedSignal, signal, untracked, viewChild } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon, LucideIdCard, LucideMonitorSmartphone, LucidePalette, LucidePanelLeft, LucideSignature, LucideSlidersHorizontal, LucideStore } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { ProfileApi } from '../../api/profile';
import { canManageTechnicalSettings } from '../../core/auth/guards';
import { ProfileWorkPreferences, type ProfileWorkOptions } from '../../core/auth/work-preferences';
import { AuthStore } from '../../core/auth/auth-store';
import type { ProfileChannel, ProfileEvent, ProfileNotificationOptions, ProfileSession, UpdateProfile } from '../../interfaces/profile';
import { ICONS } from '../../shared/icons';
import { PasswordInput } from '../../shared/password-input';
import { LoadError, Loading, Toaster } from '../../shared/ui';
import { apiMessage } from '../sales/sale-dialogs';
import { validEcuadorDocument } from '../service/intake-form';
import { AlertPreferencesForm } from '../alerts/alert-preferences';
import { ProfileSignature } from './profile-signature';
import { SidebarService } from '../../layout/company/sidebar/sidebar.service';
import { DateField } from '../../shared/date';

const TABS = [
  { id: 'datos', label: 'Datos personales', icon: ICONS.user },
  { id: 'seguridad', label: 'Seguridad', icon: ICONS.shield },
  { id: 'notificaciones', label: 'Notificaciones', icon: ICONS.bell },
  { id: 'preferencias', label: 'Preferencias', icon: LucideSlidersHorizontal.icon },
  { id: 'empresas', label: 'Empresas y roles', icon: LucideStore.icon },
] as const;
type Tab = typeof TABS[number]['id'];

/** Mi perfil: datos personales, contraseña, verificación en dos pasos, sesiones abiertas y empresas a las que pertenece. */
@Component({
  selector: 'nx-profile-page',
  imports: [DateField, ResponsiveTable, Loading, LoadError, PasswordInput, ProfileSignature, FormsModule, LucideDynamicIcon, DatePipe, RouterLink, AlertPreferencesForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './profile-page.css',
  template: `
    <div class="profile-page">
    @if (profile.isLoading() && !profile.hasValue()) {
      <nx-loading />
    } @else if (profile.error()) {
      <nx-load-error message="No pudimos cargar tu perfil." />
    } @else if (profile.value(); as p) {
      <div class="profile-heading">
        <span class="profile-avatar" aria-hidden="true">@if (p.photo; as photo) { <img [src]="photo" alt="" /> } @else { {{ p.initials }} }</span>
        <div class="min-w-0 flex-1">
          <h1 class="m-0 text-[24px] leading-tight">{{ p.fullName }}</h1>
          @if (auth.workspace(); as company) {
            <p class="profile-identity"><span class="profile-role" [attr.data-tone]="company.role === 'CompanyOwner' || company.role === 'CompanyAdmin' ? 'violet' : 'blue'">{{ company.roleName }}</span><span>{{ company.name }} · {{ p.email }}</span></p>
          } @else {
            @if (p.isPlatformAdmin) { <span class="profile-role small mt-1" data-tone="violet">Superadministrador</span> }
            <p class="profile-identity muted m-0">{{ p.email }}</p>
          }
        </div>
      </div>

      <div #tabStrip class="profile-tabs" role="tablist" aria-label="Secciones del perfil">
        @for (item of tabs; track item.id) {
          <button type="button" role="tab" [id]="'perfil-tab-' + item.id" aria-controls="perfil-panel"
            [attr.aria-selected]="tab() === item.id" [attr.tabindex]="tab() === item.id ? 0 : -1"
            (click)="selectTab(item.id)" (keydown)="tabKey($event, item.id)">
            <svg [lucideIcon]="item.icon" aria-hidden="true"></svg>{{ item.label }}
          </button>
        }
      </div>

      <div id="perfil-panel" role="tabpanel" [attr.aria-labelledby]="'perfil-tab-' + tab()">
      @if (alertsOpen()) {
        <section class="card mb-4" [hidden]="tab() !== 'notificaciones'">
          <div class="card-hd"><span class="profile-card-icon" data-tone="blue"><svg [lucideIcon]="icons.bell" aria-hidden="true"></svg></span><h3>Avisos importantes</h3></div>
          <div class="card-bd"><nx-alert-preferences /></div>
        </section>
      }
      @switch (tab()) {
        @case ('datos') {
          <div class="profile-data-grid">
            <div class="profile-stack">
              <section class="card profile-photo">
                <span class="profile-avatar profile-avatar-large" aria-hidden="true">@if (p.photo; as photo) { <img [src]="photo" alt="" /> } @else { {{ p.initials }} }</span>
                <h3>Foto de perfil</h3>
                <p class="profile-help">La ven tus compañeros y los clientes en el seguimiento de su orden.</p>
                <div class="profile-photo-actions">
                  <input #photoFile type="file" hidden accept="image/*" (change)="choosePhoto(photoFile)" />
                  <button class="btn btn-sm btn-secondary" type="button" [disabled]="busy()" (click)="photoFile.click()"><svg [lucideIcon]="icons.camera" aria-hidden="true"></svg>Cambiar foto</button>
                  <button class="btn btn-sm btn-secondary" type="button" [disabled]="busy() || !p.photo" (click)="savePhoto(null)">Quitar</button>
                </div>
                @if (mediaError(); as message) { <p role="alert" class="text-err">{{ message }}</p> }
              </section>
              <section class="card">
                <div class="card-hd"><span class="profile-card-icon" data-tone="violet"><svg [lucideIcon]="icons.signature" aria-hidden="true"></svg></span><h3>Mi firma</h3></div>
                <div class="card-bd">
                  <nx-profile-signature [image]="signature() === undefined ? p.signature ?? null : signature() ?? null" (changed)="signature.set($event)" />
                  <div class="profile-signature-footer">
                    <p class="profile-help">Se usa en "Firma de recepción" de los comprobantes.</p>
                    <button class="btn btn-sm btn-secondary" type="button" (click)="signature.set(null)">Borrar</button>
                  </div>
                </div>
              </section>
            </div>
            <section class="card">
              <div class="card-hd"><span class="profile-card-icon" data-tone="blue"><svg [lucideIcon]="icons.credential" aria-hidden="true"></svg></span><h3>Datos personales</h3></div>
              <div class="card-bd profile-fields">
                @if (error(); as message) { <p class="text-err col-span-full" role="alert">{{ message }}</p> }
                <div class="field col-span-full">
                  <label for="pf1">Nombre completo <span class="req">*</span></label>
                  <input id="pf1" class="input" autocomplete="name" [(ngModel)]="form.fullName" required />
                </div>
                <div class="field">
                  <label for="pf3">Cédula
                    @if (validDocument(p.idNumber)) {
                      <span class="profile-validation" data-tone="green" title="El dígito verificador es válido"><svg [lucideIcon]="icons.ok" aria-hidden="true"></svg>Validada</span>
                    }
                  </label>
                  <input id="pf3" class="input" readonly aria-describedby="pf3h" [value]="p.idNumber ?? ''" />
                  <small id="pf3h">Para corregirla, pídelo a tu administrador.</small>
                </div>
                <div class="field">
                  <label for="pf4">Teléfono celular</label>
                  <div class="profile-phone">
                    <span aria-hidden="true">+593</span>
                    <input id="pf4" class="input" type="tel" inputmode="tel" autocomplete="tel-national" maxlength="16"
                      [value]="phoneDraft()" [readOnly]="!!phoneChallenge()" [attr.aria-invalid]="!!phoneError()"
                      aria-describedby="pf4h" (input)="editPhone($any($event.target).value)" />
                  </div>
                  <small id="pf4h">
                    @if (phoneChallenge()) { Escribe el código que recibiste por WhatsApp. }
                    @else if (phoneChanged()) { Al guardar te enviaremos un código por WhatsApp para verificarlo. }
                    @else if (p.whatsAppVerified) { <span class="profile-validation" data-tone="green"><svg [lucideIcon]="icons.ok" aria-hidden="true"></svg>Verificado por WhatsApp</span> }
                  </small>
                  @if (phoneChallenge()) {
                    <label for="pf-phone-code">Código de WhatsApp</label>
                    <div class="profile-photo-actions">
                      <input id="pf-phone-code" class="input" inputmode="numeric" maxlength="6" autocomplete="one-time-code" [(ngModel)]="phoneCode" />
                      <button class="btn btn-sm btn-secondary" type="button" [disabled]="busy() || !validPhoneCode()" (click)="verifyPhone()">Verificar</button>
                      <button class="btn btn-sm btn-ghost" type="button" [disabled]="busy()" (click)="phoneChallenge.set(false)">Cambiar número</button>
                    </div>
                  }
                  @if (phoneError()) { <p role="alert" class="text-err">{{ phoneError() }}</p> }
                </div>
                <div class="field">
                  <label class="profile-locked" for="pf2">Correo de acceso <span><svg [lucideIcon]="icons.lock" aria-hidden="true"></svg>Solo el administrador</span></label>
                  <input id="pf2" class="input" [value]="p.email" readonly />
                </div>
                <div class="field">
                  <label class="profile-locked" for="pf5">Cargo <span><svg [lucideIcon]="icons.lock" aria-hidden="true"></svg>Solo el administrador</span></label>
                  <input id="pf5" class="input" readonly [value]="p.jobTitle ?? ''" />
                </div>
                <div class="field">
                  <label for="pf6">Ciudad</label>
                  <select id="pf6" class="input" [(ngModel)]="form.city">
                    <option [ngValue]="null">Seleccionar</option>
                    @if (p.city && !cities.includes(p.city)) { <option [ngValue]="p.city">{{ p.city }}</option> }
                    @for (city of cities; track city) { <option [ngValue]="city">{{ city }}</option> }
                  </select>
                </div>
                <div class="field">
                  <label for="pf7">Fecha de nacimiento <span class="profile-help">· opcional</span></label>
                  <nx-date-field inputId="pf7" rule="nacimiento" describedby="pf7h" [(ngModel)]="form.birthDate" />
                  <small id="pf7h">Solo para el aviso de cumpleaños en el equipo.</small>
                </div>
              </div>
            </section>
          </div>
        }
        @case ('seguridad') {
          <div class="profile-security">
            <div class="profile-stack">
            <section class="card">
              <div class="card-hd"><span class="profile-card-icon" data-tone="blue"><svg [lucideIcon]="icons.key" aria-hidden="true"></svg></span><h3>Cambiar contraseña</h3></div>
              <div class="card-bd">
                @if (passwordError(); as e) {
                  <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
                }
                <div class="field mb-3"><label for="pw1">Contraseña actual</label><nx-password-input inputId="pw1" name="current" autocomplete="current-password" [(ngModel)]="currentPassword" /></div>
                <div class="field mb-2"><label for="pw2">Nueva contraseña</label><nx-password-input inputId="pw2" name="new" autocomplete="new-password" [(ngModel)]="newPassword" /></div>
                <div class="profile-password-meter" aria-hidden="true">
                  @for (segment of [1, 2, 3, 4]; track segment) {
                    <span [class.filled]="passwordStrength() >= segment"></span>
                  }
                </div>
                <ul class="small m-0 mb-3 list-none p-0">
                  @for (r of rules; track r.label) {
                    <li class="flex items-center gap-1.5" [class.text-ok]="r.test(newPassword)" [class.muted]="!r.test(newPassword)">
                      <svg [lucideIcon]="r.test(newPassword) ? icons.ok : icons.dot" class="size-3.5" aria-hidden="true"></svg>{{ r.label }}
                    </li>
                  }
                </ul>
                <div class="field mb-2"><label for="pw3">Repetir nueva contraseña</label><nx-password-input inputId="pw3" name="repeat" autocomplete="new-password" [(ngModel)]="repeatPassword" /></div>
                @if (repeatPassword && repeatPassword !== newPassword) { <p class="small text-err" role="status">Las contraseñas deben coincidir.</p> }
                <p class="small muted mt-0">Al cambiarla se cierran tus otras sesiones abiertas.</p>
                <button class="btn btn-primary" [disabled]="busy() || !currentPassword || !strong() || newPassword !== repeatPassword" (click)="changePassword()">Cambiar contraseña</button>
              </div>
            </section>
            <section class="card">
              <div class="card-hd"><span class="profile-card-icon" data-tone="green"><svg [lucideIcon]="icons.shield" aria-hidden="true"></svg></span><h3>Verificación en dos pasos</h3>
                <input class="profile-switch" type="checkbox" role="switch" aria-label="Verificación en dos pasos"
                  [checked]="p.twoFactorEnabled || !!setup()" [disabled]="busy() || p.twoFactorEnabled"
                  (change)="$any($event.target).checked ? startTwoFactor() : setup.set(null)" />
              </div>
              <div class="card-bd">
                @if (p.twoFactorEnabled) {
                  <div class="alert alert-ok"><svg [lucideIcon]="icons.shield" aria-hidden="true"></svg><div>Activa. Al ingresar te pediremos el código de tu app autenticadora.</div></div>
                } @else if (setup(); as s) {
                  <p class="mt-0">Agrega esta clave en Google Authenticator, Microsoft Authenticator u otra app compatible y escribe el código de 6 dígitos que muestra.</p>
                  <p class="mono rounded-lg bg-muted p-3 text-center text-[15px] tracking-wider">{{ s.sharedKey }}</p>
                  @if (twoFactorError(); as e) {
                    <div class="alert alert-err" role="alert"><svg [lucideIcon]="icons.error" aria-hidden="true"></svg><div>{{ e }}</div></div>
                  }
                  <div class="flex gap-2">
                    <label class="sr-only" for="tf1">Código de verificación</label>
                    <input id="tf1" class="input mono w-40" inputmode="numeric" maxlength="6" autocomplete="one-time-code" placeholder="000000" [(ngModel)]="code" />
                    <button class="btn btn-primary" [disabled]="busy() || code.length !== 6" (click)="enableTwoFactor()">Activar</button>
                  </div>
                } @else {
                  <p class="mt-0">Protege tu cuenta con un código temporal además de tu contraseña.</p>
                }
              </div>
            </section>
            </div>
            <section class="card">
              <div class="card-hd">
                <span class="profile-card-icon" data-tone="amber"><svg [lucideIcon]="icons.devices" aria-hidden="true"></svg></span><h3>Sesiones activas</h3>
                @if (p.sessions.length > 1) {
                  <span class="end"><button class="btn btn-sm btn-secondary profile-danger" [disabled]="busy()" (click)="run(api.revokeOthers(), 'Se cerraron tus otras sesiones.')">Cerrar las demás</button></span>
                }
              </div>
              <ul class="profile-sessions">
                @for (s of sessions(); track s.id) {
                  <li class="profile-session">
                    <span class="profile-card-icon profile-device"><svg [lucideIcon]="icons.devices" aria-hidden="true"></svg></span>
                    <div class="profile-session-details">
                      <div>{{ s.device }} @if (s.current) { <span class="profile-role" data-tone="green">Esta sesión</span> }</div>
                      <small [attr.title]="s.lastActiveAt | date: 'dd/MM/yyyy HH:mm'">{{ activity(s) }}</small>
                    </div>
                    @if (!s.current) {
                      <button class="btn btn-sm btn-secondary" [disabled]="busy()" (click)="run(api.revokeSession(s.id), 'Sesión cerrada.')">Cerrar sesión</button>
                    }
                  </li>
                }
              </ul>
              <div class="card-bd border-t border-line small muted">
                <p class="m-0">Cuenta creada el {{ p.createdAt | date: 'dd/MM/yyyy' }}.</p>
                <p class="m-0">Si no reconoces una sesión, ciérrala y cambia tu contraseña.</p>
              </div>
            </section>
          </div>
        }
        @case ('notificaciones') {
          @if (noticeDraft(); as notice) {
            <div class="profile-stack">
              <section class="card">
                <div class="card-hd"><span class="profile-card-icon" data-tone="blue"><svg [lucideIcon]="icons.bell" aria-hidden="true"></svg></span><h3>Otros avisos</h3></div>
                <table nxResponsiveTable="Avisos" class="profile-notices">
                  <thead><tr><th data-rt="titulo" data-rt-icon="user" scope="col">Aviso</th>@for (channel of notificationChannels; track channel.id) { <th data-rt="dato" scope="col">{{ channel.label }}</th> }</tr></thead>
                  <tbody>
                    @for (event of notificationEvents; track event.id) {
                      <tr>
                        <th scope="row">{{ event.label }}<small>{{ event.help }}</small></th>
                        @for (channel of notificationChannels; track channel.id) {
                          <td>
                            <input type="checkbox" class="profile-switch" role="switch" [attr.aria-label]="event.label + ' · ' + channel.label"
                              [checked]="notice.channels[event.id][channel.id]" (change)="setChannel(event.id, channel.id, $any($event.target).checked)" />
                          </td>
                        }
                      </tr>
                    }
                  </tbody>
                </table>
              </section>
              <section class="card">
                <div class="card-hd"><span class="profile-card-icon" data-tone="violet"><svg [lucideIcon]="icons.clock" aria-hidden="true"></svg></span><h3>No molestar</h3>
                  <input type="checkbox" class="profile-switch" role="switch" aria-label="No molestar" [checked]="notice.quiet" (change)="setNotice('quiet', $any($event.target).checked)" />
                </div>
                <div class="card-bd">
                  <div class="profile-quiet">
                    <span>Pausar correo y WhatsApp entre</span>
                    <input type="time" class="input" aria-label="Inicio de No molestar" [ngModel]="notice.start" (ngModelChange)="setNotice('start', $event)" />
                    <span>y</span>
                    <input type="time" class="input" aria-label="Fin de No molestar" [ngModel]="notice.end" (ngModelChange)="setNotice('end', $event)" />
                  </div>
                  <small class="profile-help">Los avisos en Nexo siguen llegando.</small>
                  @if (!noticeValid()) { <p role="alert" class="text-err">Selecciona dos horas distintas.</p> }
                </div>
              </section>
            </div>
          } @else if (notificationOptions.error()) {
            <nx-load-error message="No pudimos cargar tus preferencias de notificación.">
              <button class="btn btn-secondary" type="button" (click)="notificationOptions.reload()">Reintentar</button>
            </nx-load-error>
          } @else { <nx-loading /> }
        }
        @case ('preferencias') {
          @if (manageCompanySettings()) {
            <section class="card mb-4">
              <div class="card-hd"><span class="profile-card-icon" data-tone="violet"><svg [lucideIcon]="icons.wrench" aria-hidden="true"></svg></span><h3>Configuración de la empresa</h3></div>
              <div class="card-bd flex flex-wrap gap-2">
                <a class="btn btn-secondary" routerLink="/app/configuracion">Datos y módulos de la empresa</a>
                <a class="btn btn-secondary" routerLink="/app/configuracion/servicio-tecnico">Preferencias de servicio técnico</a>
              </div>
            </section>
          }
          <div class="profile-security">
            <section class="card">
              <div class="card-hd"><span class="profile-card-icon" data-tone="blue"><svg [lucideIcon]="icons.palette" aria-hidden="true"></svg></span><h3>Apariencia</h3></div>
              <div class="card-bd profile-theme">
                <button type="button" aria-pressed="true"><span class="profile-theme-preview"></span>Claro</button>
                <button type="button" disabled><span class="profile-theme-preview dark"></span>Oscuro <small>Próximamente</small></button>
                <button type="button" disabled><span class="profile-theme-preview system"></span>Según el sistema <small>Próximamente</small></button>
              </div>
            </section>
            @let work = workDraft();
            <section class="card">
              <div class="card-hd"><span class="profile-card-icon" data-tone="teal"><svg [lucideIcon]="icons.panel" aria-hidden="true"></svg></span><h3>Pantalla de trabajo</h3></div>
              <div class="card-bd profile-work">
                <label class="profile-work-switch">
                  <input type="checkbox" class="profile-switch" role="switch" [checked]="work.collapsed" (change)="changeWork('collapsed', $any($event.target).checked)" />
                  <span>Abrir con el menú lateral contraído<small>Más espacio para el tablero y las tablas.</small></span>
                </label>
                <label class="profile-work-row">
                  <span>Pantalla de inicio<small>Lo primero que ves al entrar.</small></span>
                  <select class="input" [ngModel]="work.home" (ngModelChange)="changeWork('home', $event)">
                    <option value="inicio">Inicio</option>
                    @if (auth.can('Service')) { <option value="servicio-tecnico">Servicio técnico</option> }
                    @if (auth.can('Visits') || auth.can('Service')) { <option value="visitas">Visitas en sitio</option> }
                  </select>
                </label>
                <label class="profile-work-row">
                  <span>Vista de Servicio técnico</span>
                  <select class="input" [ngModel]="work.board" (ngModelChange)="changeWork('board', $event)">
                    <option value="bandeja">Bandeja</option><option value="lista">Lista</option>
                  </select>
                </label>
                <label class="profile-work-switch">
                  <input type="checkbox" class="profile-switch" role="switch" [checked]="work.recents" (change)="changeWork('recents', $any($event.target).checked)" />
                  Mostrar "Recientes" en el menú lateral
                </label>
              </div>
            </section>
          </div>
        }
        @case ('empresas') {
          <section class="card">
            <div class="card-hd"><span class="profile-card-icon" data-tone="green"><svg [lucideIcon]="icons.store" aria-hidden="true"></svg></span><h3>Empresas donde trabajas</h3></div>
            @for (m of p.memberships; track m.companyId) {

              <article class="profile-company" [attr.aria-label]="m.company">
                <span class="profile-company-logo" [style.background]="workspaceLogo(m.companyId)?.logoBackground" aria-hidden="true">{{ workspaceLogo(m.companyId)?.logoInitials || companyInitials(m.company) }}</span>
                <div class="profile-company-copy">
                  <div class="profile-company-name">
                    <strong>{{ m.company }}</strong><span class="profile-role" [attr.data-tone]="isAdministrator(m.companyId) ? 'violet' : 'blue'">{{ m.role }}</span>
                    @if (m.current) { <span class="profile-role" data-tone="green">Empresa actual</span> }
                  </div>
                  <p class="profile-help">Sucursales: {{ m.branches.length ? m.branches.join(', ') : 'Todas' }}</p>
                  @if (m.current) {
                    <ul class="profile-permissions" aria-label="Permisos">
                      @for (permission of permissions(); track permission.label) {
                        <li [class.allowed]="permission.allowed" [attr.data-tone]="permission.allowed ? 'green' : null" [attr.aria-label]="(permission.allowed ? 'Permitido: ' : 'Bloqueado: ') + permission.label">
                          <svg [lucideIcon]="permission.allowed ? icons.ok : icons.lock" aria-hidden="true"></svg>{{ permission.label }}
                        </li>
                      }
                    </ul>
                  }
                </div>
                @if (!m.current && !p.isPlatformAdmin) {
                  <button type="button" class="btn btn-sm btn-secondary" [disabled]="busy()" (click)="switchWorkspace(m.companyId)">Cambiar a esta empresa</button>
                }
              </article>
            } @empty { <p class="card-bd profile-help">No tienes empresas asignadas.</p> }
            @if (workspaceError()) { <p class="card-bd text-err" role="alert">{{ workspaceError() }}</p> }
          </section>
          <p class="profile-help mt-3">Los roles y permisos los asigna el administrador de cada empresa.</p>
        }
      }
      </div>
      @if (hasUnsavedChanges()) {
        <div class="profile-save">
          @if (error(); as message) { <p class="profile-save-error text-err" role="alert">{{ message }}</p> }
          <span role="status"><i class="profile-unsaved-dot" data-tone="amber" aria-hidden="true"></i>Tienes cambios sin guardar</span>
          <button class="btn btn-secondary" type="button" [disabled]="busy()" (click)="discardDraft()">Descartar</button>
          <button class="btn btn-primary" type="button" [disabled]="busy() || !form.fullName.trim() || !noticeValid()" (click)="saveData()">Guardar cambios</button>
        </div>
      }
    }
    </div>
  `,
})
export class ProfilePage {
  protected readonly auth = inject(AuthStore);
  protected readonly manageCompanySettings = computed(() => canManageTechnicalSettings(this.auth));
  protected readonly api = inject(ProfileApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = {
    ...ICONS,
    credential: LucideIdCard.icon,
    signature: LucideSignature.icon,
    devices: LucideMonitorSmartphone.icon,
    palette: LucidePalette.icon,
    panel: LucidePanelLeft.icon,
    store: LucideStore.icon,
  };
  protected readonly profile = rxResource({ stream: () => this.api.get() });
  protected readonly sessions = computed(() => this.profile.hasValue()
    ? [...this.profile.value().sessions].sort((first, next) => Number(next.current) - Number(first.current))
    : []);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly sidebar = inject(SidebarService);
  protected readonly tabs = TABS;
  protected readonly tab = signal<Tab>('datos');
  private readonly alerts = viewChild(AlertPreferencesForm);
  /** Se conserva al cambiar de pestaña para no perder lo que se editó. */
  protected readonly alertsOpen = linkedSignal<boolean, boolean>({
    source: () => this.tab() === 'notificaciones' && !!this.auth.workspace() && !this.auth.support(),
    computation: (open, previous) => open || !!previous?.value,
  });
  private readonly tabStrip = viewChild<ElementRef<HTMLDivElement>>('tabStrip');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly passwordError = signal<string | null>(null);
  protected readonly twoFactorError = signal<string | null>(null);
  protected readonly setup = signal<{ sharedKey: string; authenticatorUri: string } | null>(null);
  protected readonly rules = [
    { label: 'Al menos 10 caracteres', test: (v: string) => v.length >= 10 },
    { label: 'Una letra mayúscula', test: (v: string) => /[A-Z]/.test(v) },
    { label: 'Una letra minúscula', test: (v: string) => /[a-z]/.test(v) },
    { label: 'Un número', test: (v: string) => /[0-9]/.test(v) },
    { label: 'Un símbolo', test: (v: string) => /[\p{P}\p{S}]/u.test(v) },
  ];
  protected form: UpdateProfile = { fullName: '', city: null, birthDate: null, emailNotifications: true };
  protected readonly cities = ['Daule', 'Guayaquil', 'Samborondón', 'Durán', 'Quito', 'Cuenca', 'Otra'];
  private readonly browserWork = inject(ProfileWorkPreferences);
  private readonly initialCollapsed = this.sidebar.isCollapsed();
  private readonly initialBoard = (() => {
    try { return localStorage.getItem('nexo.servicio.vista') === 'lista' ? 'lista' : 'bandeja'; }
    catch { return 'bandeja'; }
  })();
  private readonly savedWork = computed<ProfileWorkOptions>(() => this.browserWork.read(this.auth.user()?.id) ?? {
    collapsed: this.initialCollapsed, home: 'inicio', board: this.initialBoard, recents: true,
  });
  protected readonly workDraft = linkedSignal(() => this.savedWork());
  protected readonly workspaceError = signal('');
  protected readonly permissions = computed(() => [
    { label: 'Registrar y atender órdenes', allowed: this.auth.can('Service', 'Create') && this.auth.can('Service', 'Edit') },
    { label: 'Visitas en sitio', allowed: this.auth.can('Visits') || this.auth.can('Service') },
    { label: 'Ver inventario', allowed: this.auth.can('Inventory') },
    { label: 'Ver clientes', allowed: this.auth.can('Customers') || this.auth.workspace()?.role === 'Technician' && this.auth.can('Service') },
    { label: 'Configuración de la empresa', allowed: this.manageCompanySettings() },
    { label: 'Ajustes de inventario', allowed: this.auth.can('Inventory', 'Edit') },
  ]);

  protected changeWork<K extends keyof ProfileWorkOptions>(key: K, value: ProfileWorkOptions[K]): void {
    this.workDraft.update(current => ({ ...current, [key]: value }));
  }

  private workChanged(): boolean {
    return JSON.stringify(this.savedWork()) !== JSON.stringify(this.workDraft());
  }

  protected workspaceLogo(id: string) {
    return this.auth.session()?.workspaces.find(workspace => workspace.id === id);
  }

  protected isAdministrator(id: string): boolean {
    const role = this.workspaceLogo(id)?.role;
    return role === 'CompanyOwner' || role === 'CompanyAdmin';
  }

  protected companyInitials(name: string): string {
    return name.trim().split(/\s+/).slice(0, 2).map(part => part[0] ?? '').join('').toUpperCase();
  }

  protected async switchWorkspace(id: string): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.workspaceError.set('');
    try {
      const session = await this.auth.switchCompany(id);
      this.profile.reload();
      this.toaster.show(`Ahora trabajas en ${session.workspace?.name}.`);
    } catch (error) {
      this.workspaceError.set(apiMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected readonly notificationChannels = [
    { id: 'inApp', label: 'En Nexo' }, { id: 'email', label: 'Correo' }, { id: 'whatsApp', label: 'WhatsApp' },
  ] as const;
  protected readonly notificationEvents = [
    { id: 'visit', label: 'Me asignan una visita', help: 'Con la dirección y la hora' },
    { id: 'order', label: 'Me asignan una orden', help: 'Equipo y cliente' },
    { id: 'quote', label: 'El cliente aprobó un presupuesto', help: 'Para empezar la reparación' },
    { id: 'support', label: 'Soporte respondió mi ticket', help: 'Mensaje del desarrollador' },
    { id: 'tool', label: 'Tengo una herramienta por devolver', help: 'Un día antes de la fecha' },
    { id: 'kit', label: 'Mi kit necesita reposición', help: 'Cuando algo baja de la mitad' },
  ] as const;
  protected readonly notificationOptions = rxResource({ stream: () => this.api.notifications() });
  protected readonly noticeDraft = linkedSignal(() => this.notificationOptions.hasValue() ? this.notificationOptions.value() : null);
  protected readonly noticeValid = computed(() => {
    const notice = this.noticeDraft();
    return !notice || !!notice.start && !!notice.end && (!notice.quiet || notice.start !== notice.end);
  });

  protected setChannel(event: ProfileEvent, channel: ProfileChannel, enabled: boolean): void {
    this.noticeDraft.update(draft => draft && {
      ...draft,
      channels: { ...draft.channels, [event]: { ...draft.channels[event], [channel]: enabled } },
    });
  }

  protected setNotice<K extends 'quiet' | 'start' | 'end'>(key: K, value: ProfileNotificationOptions[K]): void {
    this.noticeDraft.update(draft => draft && { ...draft, [key]: value });
  }

  protected readonly phoneDraft = linkedSignal(() =>
    this.localPhone(this.profile.hasValue() ? this.profile.value().phone : null));
  protected readonly phoneChallenge = signal(false);
  protected readonly phoneError = signal('');
  protected phoneCode = '';

  protected editPhone(value: string): void {
    this.phoneError.set('');
    this.phoneDraft.set(value);
  }

  private phoneDigits(): string {
    return this.phoneDraft().replace(/^\s*\+593/, '').replace(/\s/g, '');
  }

  protected phoneChanged(): boolean {
    return !this.phoneChallenge() && this.profile.hasValue() &&
      this.phoneDigits() !== this.localPhone(this.profile.value().phone).replace(/\s/g, '');
  }

  protected validPhoneCode(): boolean {
    return /^\d{6}$/.test(this.phoneCode);
  }

  protected async verifyPhone(): Promise<void> {
    if (!this.validPhoneCode() || this.busy()) return;
    this.busy.set(true);
    this.phoneError.set('');
    try {
      const verified = await firstValueFrom(this.api.verifyPhone(this.phoneCode));
      if (this.profile.hasValue()) this.profile.set({ ...this.profile.value(), phone: verified.telefono, whatsAppVerified: verified.verificado });
      this.phoneCode = '';
      this.phoneChallenge.set(false);
      this.toaster.show('Teléfono verificado por WhatsApp.');
    } catch (error) {
      this.phoneError.set(apiMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected readonly signature = signal<string | null | undefined>(undefined);
  protected readonly mediaError = signal('');
  private savedForm: UpdateProfile | null = null;
  protected currentPassword = '';
  protected newPassword = '';
  protected repeatPassword = '';
  protected code = '';

  constructor() {
    afterRenderEffect(() => {
      const strip = this.tabStrip()?.nativeElement;
      const active = strip?.querySelector<HTMLElement>('#perfil-tab-' + this.tab());
      if (!strip || !active) return;
      const outer = strip.getBoundingClientRect();
      const inner = active.getBoundingClientRect();
      if (inner.left < outer.left) strip.scrollLeft += inner.left - outer.left;
      else if (inner.right > outer.right) strip.scrollLeft += inner.right - outer.right;
    });
    // Quien debe activar la verificación en dos pasos llega directo a donde se activa.
    if (this.auth.session()?.rules?.mustEnableTwoFactor) this.tab.set('seguridad');
    const section = toSignal(this.route.paramMap);
    effect(() => {
      const id = section()?.get('seccion');
      if (id) this.tab.set(TABS.find(item => item.id === id)?.id ?? 'datos');
    });
    effect(() => {
      const p = this.profile.value();
      if (!p) return;
      untracked(() => {
        if (!this.hasUnsavedChanges()) {
          this.savedForm = { fullName: p.fullName, city: p.city, birthDate: p.birthDate, emailNotifications: p.emailNotifications };
          this.discardDraft();
        }
      });
    });
  }

  hasUnsavedChanges(): boolean {
    const saved = this.savedForm;
    return !!this.alerts()?.changed() || this.phoneChanged() || this.workChanged() || this.noticesChanged() || this.signature() !== undefined || !!saved && (saved.fullName !== this.form.fullName || saved.city !== this.form.city ||
      saved.birthDate !== this.form.birthDate || saved.emailNotifications !== this.form.emailNotifications);
  }

  private noticesChanged(): boolean {
    return this.notificationOptions.hasValue() &&
      JSON.stringify(this.notificationOptions.value()) !== JSON.stringify(this.noticeDraft());
  }

  discardDraft(resetPhone = true): void {
    if (resetPhone && !this.phoneChallenge()) {
      this.phoneDraft.set(this.localPhone(this.profile.hasValue() ? this.profile.value().phone : null));
      this.phoneError.set('');
    }
    this.alerts()?.discard();
    this.workDraft.set(this.savedWork());
    if (this.notificationOptions.hasValue()) this.noticeDraft.set(this.notificationOptions.value());
    this.signature.set(undefined);
    if (this.savedForm) this.form = { ...this.savedForm };
    this.error.set(null);
  }

  protected selectTab(tab: Tab): void {
    if (this.route.snapshot.paramMap.has('seccion')) {
      void this.router.navigate(['/app/perfil', tab]);
    } else {
      this.tab.set(tab);
    }
  }

  protected tabKey(event: KeyboardEvent, tab: Tab): void {
    const current = TABS.findIndex(item => item.id === tab);
    const movement = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
    if (!movement) return;
    event.preventDefault();
    const next = TABS[(current + movement + TABS.length) % TABS.length].id;
    this.selectTab(next);
    (event.currentTarget as HTMLElement).parentElement?.querySelector<HTMLElement>('#perfil-tab-' + next)?.focus();
  }

  protected passwordStrength(): number {
    return Math.min(4, this.rules.filter(rule => rule.test(this.newPassword)).length);
  }

  protected activity(session: ProfileSession): string {
    if (session.current) return 'Este dispositivo · Activa ahora';
    const elapsed = Math.max(0, Date.now() - Date.parse(session.lastActiveAt));
    const units = [[86_400_000, 'day'], [3_600_000, 'hour'], [60_000, 'minute']] as const;
    const [unit, name] = units.find(([unit]) => elapsed >= unit) ?? units[2];
    const amount = Math.floor(elapsed / unit);
    if (!amount) return 'Hace un momento';
    const text = new Intl.RelativeTimeFormat('es', { numeric: 'always' }).format(-amount, name);
    return text.charAt(0).toUpperCase() + text.slice(1);
  }

  protected strong(): boolean {
    return this.rules.every((r) => r.test(this.newPassword));
  }

  protected validDocument(id: string | null): boolean {
    return !!id && id.length === 10 && validEcuadorDocument(id);
  }

  protected localPhone(value: string | null): string {
    const number = (value ?? '').replace(/^\+593\s*/, '');
    return number.replace(/^(\d{2})(\d{3})(\d{4})$/, '$1 $2 $3');
  }

  protected choosePhoto(input: HTMLInputElement): void {
    const file = input.files?.item(0);
    input.value = '';
    if (file) void this.savePhoto(file);
  }

  protected async savePhoto(file: File | null): Promise<void> {
    if (this.busy()) return;
    if (file && file.size > 2 * 1024 * 1024) {
      this.mediaError.set('Adjunta una imagen de hasta 2 MB.');
      return;
    }
    this.mediaError.set('');
    this.busy.set(true);
    try {
      const saved = await firstValueFrom(this.api.photo(file));
      if (this.profile.hasValue()) this.profile.set({ ...this.profile.value(), photo: saved.value });
      await this.auth.refresh();
      this.toaster.show(file ? 'Foto de perfil actualizada.' : 'Foto de perfil quitada.');
    } catch (error) {
      this.mediaError.set(apiMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected async saveData(): Promise<void> {
    if (!this.noticeValid()) return;
    const number = this.phoneChanged() ? this.phoneDigits() : null;
    if (number !== null && !/^9\d{8}$/.test(number)) {
      this.phoneError.set('Escribe 9 dígitos que empiecen en 9.');
      this.selectTab('datos');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const alerts = this.alerts();
      if (alerts?.changed() && !(await alerts.save())) {
        this.selectTab('notificaciones');
        return;
      }
      const notice = this.noticeDraft();
      if (notice && this.noticesChanged()) {
        this.notificationOptions.set(await firstValueFrom(this.api.saveNotifications(notice)));
      }
      const signature = this.signature();
      if (signature !== undefined) {
        const png = signature ? new Blob([Uint8Array.from(atob(signature.split(',')[1]), char => char.charCodeAt(0))], { type: 'image/png' }) : null;
        const saved = await firstValueFrom(this.api.signature(png));
        if (this.profile.hasValue()) this.profile.set({ ...this.profile.value(), signature: saved.value });
        this.signature.set(undefined);
      }
      const updated = await firstValueFrom(this.api.update({ ...this.form, birthDate: this.form.birthDate || null }));
      const userId = this.auth.user()?.id;
      const work = this.workDraft();
      if (userId && this.workChanged()) {
        this.browserWork.save(userId, work);
        if (work.collapsed !== this.sidebar.isCollapsed()) this.sidebar.toggle();
      }
      this.savedForm = { fullName: updated.fullName, city: updated.city, birthDate: updated.birthDate, emailNotifications: updated.emailNotifications };
      this.discardDraft(false);
      this.profile.set(updated);
      await this.auth.refresh();
      if (number !== null) {
        try {
          await firstValueFrom(this.api.requestPhone(number));
          this.phoneChallenge.set(true);
          this.phoneCode = '';
          this.selectTab('datos');
          this.toaster.show('Enviamos un código por WhatsApp.');
        } catch (error) {
          this.phoneError.set(apiMessage(error));
          this.selectTab('datos');
        }
      } else {
        this.toaster.show('Cambios guardados');
      }
    } catch (e) {
      this.error.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async changePassword(): Promise<void> {
    this.busy.set(true);
    this.passwordError.set(null);
    try {
      await firstValueFrom(this.api.changePassword({ currentPassword: this.currentPassword, newPassword: this.newPassword }), { defaultValue: undefined });
      this.currentPassword = '';
      this.newPassword = '';
      this.repeatPassword = '';
      this.toaster.show('Contraseña cambiada. Cerramos tus otras sesiones.');
      this.profile.reload();
    } catch (e) {
      this.passwordError.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async startTwoFactor(): Promise<void> {
    this.busy.set(true);
    try {
      this.setup.set(await firstValueFrom(this.api.twoFactorSetup()));
    } catch (e) {
      this.toaster.show(apiMessage(e), 'err');
    } finally {
      this.busy.set(false);
    }
  }

  protected async enableTwoFactor(): Promise<void> {
    this.busy.set(true);
    this.twoFactorError.set(null);
    try {
      await firstValueFrom(this.api.enableTwoFactor(this.code), { defaultValue: undefined });
      this.setup.set(null);
      this.code = '';
      this.toaster.show('Verificación en dos pasos activada.');
      // La sesión deja de estar limitada a Mi perfil.
      if (this.auth.session()?.rules?.mustEnableTwoFactor) await this.auth.refresh();
      this.profile.reload();
    } catch (e) {
      this.twoFactorError.set(apiMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async run(call: Observable<void>, message: string): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(call, { defaultValue: undefined });
      this.toaster.show(message);
    } catch (e) {
      this.toaster.show(apiMessage(e), 'err');
    } finally {
      this.profile.reload();
      this.busy.set(false);
    }
  }
}
