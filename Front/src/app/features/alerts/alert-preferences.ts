import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { Api, ApiError } from '../../api/core';
import { PushDevice } from '../../core/push-device';
import { ICONS } from '../../shared/icons';
import { Toaster } from '../../shared/toaster';
import { LoadError, Loading } from '../../shared/ui';

type Topic = 'lateOrders' | 'decisions' | 'lowStock' | 'digest' | 'billing';
interface TopicChannels { push: boolean; email: boolean }
interface AlertPreferences {
  saved: boolean;
  push: boolean;
  email: boolean;
  whatsApp: boolean;
  topics: Partial<Record<Topic, TopicChannels>>;
  suggested: Partial<Record<Topic, TopicChannels>>;
  emailAddress: string;
  loginEmail: string;
  pendingEmail: string | null;
  whatsAppConnected: boolean;
  phoneVerified: boolean;
}

const TOPICS: { id: Topic; label: string; help: string }[] = [
  { id: 'lateOrders', label: 'Órdenes atrasadas', help: 'pasaron la fecha prometida al cliente' },
  { id: 'decisions', label: 'Decisiones pendientes', help: 'presupuestos sin respuesta, equipos sin retirar o sin técnico' },
  { id: 'lowStock', label: 'Stock bajo el mínimo', help: 'productos por pedir, una vez al día' },
  { id: 'digest', label: 'Resumen del día', help: 'cada tarde a las 18:00' },
  { id: 'billing', label: 'Tu plan y facturación', help: 'el correo siempre llega' },
];

/** Canales, correo y tipos de aviso. Lo usan la activación (con la propuesta inicial) y Mi perfil → Notificaciones. */
@Component({
  selector: 'nx-alert-preferences',
  exportAs: 'alerts',
  imports: [LoadError, Loading, LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './alert-preferences.css',
  templateUrl: './alert-preferences.html',
})
export class AlertPreferencesForm {
  private readonly api = inject(Api);
  private readonly toaster = inject(Toaster);
  protected readonly device = inject(PushDevice);
  protected readonly icons = ICONS;

  /** Durante la activación se parte de la propuesta y no de lo que ya llega. */
  readonly onboarding = input(false);

  protected readonly saved = rxResource({ stream: () => this.api.get<AlertPreferences>('/profile/avisos') });
  protected readonly draft = linkedSignal<AlertPreferences | null>(() => {
    if (!this.saved.hasValue()) return null;
    const value = this.saved.value();
    const start = this.onboarding() && !value.saved ? { ...value, topics: value.suggested } : value;
    return { ...start, emailAddress: value.pendingEmail ?? value.emailAddress };
  });
  protected readonly topics = computed(() => TOPICS.filter((topic) => !!this.draft()?.topics[topic.id]));
  protected readonly mailColumn = computed(() => !!this.draft() && (this.draft()!.email || this.draft()!.whatsApp));
  readonly busy = signal(false);
  protected readonly resending = signal(false);
  readonly error = signal('');
  readonly ready = computed(() => !!this.draft());
  /** Push no cuenta: se guarda al activarlo. */
  readonly changed = computed(() => {
    const draft = this.draft();
    if (!draft || !this.saved.hasValue()) return false;
    const { topics, email, whatsApp, emailAddress, pendingEmail } = this.saved.value();
    return JSON.stringify([topics, email, whatsApp, pendingEmail ?? emailAddress]) !==
      JSON.stringify([draft.topics, draft.email, draft.whatsApp, draft.emailAddress]);
  });

  protected set<K extends 'email' | 'whatsApp' | 'emailAddress'>(key: K, value: AlertPreferences[K]): void {
    this.draft.update((draft) => draft && { ...draft, [key]: value });
  }

  /** El permiso del navegador solo se puede pedir con un clic: el canal se activa en ese momento y no al guardar. */
  protected async setPush(input: HTMLInputElement): Promise<void> {
    const enabled = input.checked;
    const done = await this.device.set(enabled);
    if (done) this.draft.update((draft) => draft && { ...draft, push: enabled });
    else input.checked = !enabled;
  }

  protected setTopic(topic: Topic, channel: keyof TopicChannels, enabled: boolean): void {
    this.draft.update((draft) => draft && {
      ...draft,
      topics: { ...draft.topics, [topic]: { ...draft.topics[topic]!, [channel]: enabled } },
    });
  }

  protected async resend(): Promise<void> {
    this.resending.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.api.post<void>('/profile/avisos/reenviar'));
      this.toaster.show('Enviamos otro enlace.');
    } catch (e) {
      this.error.set((e as ApiError).message);
    } finally {
      this.resending.set(false);
    }
  }

  discard(): void {
    if (!this.saved.hasValue()) return;
    const value = this.saved.value();
    this.error.set('');
    this.draft.update((draft) => ({ ...value, push: draft?.push ?? value.push, emailAddress: value.pendingEmail ?? value.emailAddress }));
  }

  async save(): Promise<boolean> {
    const draft = this.draft();
    if (!draft || this.busy()) return false;
    this.busy.set(true);
    this.error.set('');
    try {
      const { email, whatsApp, topics, emailAddress } = draft;
      const push = draft.push || this.device.subscribed();
      this.saved.set(await firstValueFrom(this.api.put<AlertPreferences>('/profile/avisos', { push, email, whatsApp, topics, emailAddress: emailAddress.trim() })));
      return true;
    } catch (e) {
      this.error.set((e as ApiError).message);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
