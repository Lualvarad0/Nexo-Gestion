import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, linkedSignal, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DomSanitizer } from '@angular/platform-browser';
import {
  LucideBellRing, LucideChartColumn, LucideCircleCheck, LucideCircleDollarSign, LucideCircleX, LucideDynamicIcon, LucideInbox, LucideKeyRound, LucideMailCheck, LucideMailOpen, LucideMailPlus,
  LucideMails, LucideMonitor, LucideMousePointerClick, LucidePackage, LucidePartyPopper, LucidePause, LucidePlay, LucideRotateCcw, LucideRotateCcwClock, LucideSave, LucideSend,
  LucideServerCog, LucideShieldUser, LucideSmartphone, LucideTriangleExclamationPoint, LucideUserPlus, type LucideIconData,
} from '@lucide/angular';
import { firstValueFrom, switchMap, timer } from 'rxjs';
import type { ApiError } from '../../../api/core';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { Modal } from '../../../shared/modal';
import { Toaster } from '../../../shared/toaster';
import type { HasUnsavedChanges } from '../../../shared/unsaved-changes.guard';
import { EmailTemplatesApi, type EmailContent, type EmailPreview, type EmailTemplate, type EmailTemplates, type EmailVersion } from './emails-data';

type TextField = 'senderName' | 'replyTo' | 'subject' | 'preview' | 'title' | 'body' | 'button' | 'footer';

const LOOK: Record<string, [LucideIconData, string]> = {
  invitation: [LucideMailPlus.icon, 'b'], reminder: [LucideBellRing.icon, 'a'], member: [LucideUserPlus.icon, 't'], welcome: [LucidePartyPopper.icon, 'g'],
  password: [LucideKeyRound.icon, 'v'], 'alert-email': [LucideMailCheck.icon, 'b'], support: [LucideShieldUser.icon, 'r'], 'support-ended': [LucideShieldUser.icon, 'g'], suspended: [LucidePause.icon, 'a'],
  reactivated: [LucidePlay.icon, 'g'], digest: [LucideChartColumn.icon, 'v'], 'plan-changed': [LucidePackage.icon, 'v'], 'plan-price': [LucideCircleDollarSign.icon, 'a'],
};

/** Editor de los correos que Nexo envía a los clientes. */
@Component({
  selector: 'nx-emails-page',
  imports: [DatePipe, LucideDynamicIcon, Modal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './emails-page.css'],
  templateUrl: './emails-page.html',
  host: { '(window:beforeunload)': 'warnUnload($event)' },
})
export class EmailsPage implements HasUnsavedChanges {
  private readonly api = inject(EmailTemplatesApi);
  private readonly toaster = inject(Toaster);
  private readonly dialogs = inject(ConfirmDialogService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly frame = viewChild<ElementRef<HTMLIFrameElement>>('frame');
  private readonly bodyField = viewChild<ElementRef<HTMLTextAreaElement>>('bodyField');
  private lastField: HTMLInputElement | HTMLTextAreaElement | null = null;

  protected readonly icons = {
    mail: LucideMails.icon, history: LucideRotateCcwClock.icon, server: LucideServerCog.icon, warning: LucideTriangleExclamationPoint.icon, ok: LucideCircleCheck.icon,
    error: LucideCircleX.icon, original: LucideRotateCcw.icon, send: LucideSend.icon, save: LucideSave.icon, desktop: LucideMonitor.icon, mobile: LucideSmartphone.icon,
  };
  protected readonly look = LOOK;
  protected readonly lifetimes = [3, 7, 14];

  protected readonly list = rxResource({ stream: () => this.api.list() });
  protected readonly data = linkedSignal<EmailTemplates | undefined, EmailTemplates | undefined>({
    source: () => (this.list.hasValue() ? this.list.value() : undefined), computation: (value, previous) => value ?? previous?.value,
  });
  protected readonly groups = computed(() => {
    const groups: { label: string; items: EmailTemplate[] }[] = [];
    for (const item of this.data()?.templates ?? []) {
      if (groups.at(-1)?.label !== item.group) groups.push({ label: item.group, items: [] });
      groups.at(-1)!.items.push(item);
    }
    return groups;
  });
  protected readonly key = signal('invitation');
  protected readonly template = computed(() => this.data()?.templates.find((t) => t.key === this.key()));
  /** Lo que se está editando. Vuelve a lo guardado al cambiar de plantilla o al guardar otra versión. */
  protected readonly draft = linkedSignal<EmailVersion | undefined, EmailContent | undefined>({
    source: () => this.template()?.current,
    computation: (current, previous) => (current && previous?.source?.version === current.version && previous.source.content === current.content ? previous.value : current?.content),
  });
  protected readonly dirty = computed(() => JSON.stringify(this.draft()) !== JSON.stringify(this.template()?.current.content));

  protected readonly sample = signal(0);
  protected readonly highlight = signal(true);
  protected readonly device = signal<'desktop' | 'mobile'>('desktop');
  protected readonly rendered = rxResource({
    params: () => { const content = this.draft(); return content && { key: this.key(), content, sample: this.sample(), highlight: this.highlight() }; },
    stream: ({ params: p }) => timer(200).pipe(switchMap(() => this.api.preview(p.key, p.content, p.sample, p.highlight))),
  });
  protected readonly preview = linkedSignal<EmailPreview | undefined, EmailPreview | undefined>({
    source: () => (this.rendered.hasValue() ? this.rendered.value() : undefined), computation: (value, previous) => value ?? previous?.value,
  });
  /** El HTML viene escapado del servidor y se muestra en un marco sin permiso para ejecutar nada. */
  protected readonly html = computed(() => this.sanitizer.bypassSecurityTrustHtml(this.preview()?.html ?? ''));
  protected readonly issues = computed(() => {
    const issues = this.preview()?.issues ?? [];
    return this.data()?.server.test ? [...issues, { level: 'warning' as const, field: null, text: 'Servidor de pruebas: la prueba llegará a Mailpit, no a tu bandeja' }] : issues;
  });
  protected readonly errors = computed(() => Object.fromEntries(this.issues().filter((i) => i.level === 'error').map((i) => [i.field ?? '', i.text])));
  protected readonly invalid = computed(() => this.issues().some((i) => i.level === 'error'));
  protected readonly funnel = computed(() => {
    const m = this.template()?.metrics;
    if (!m) return [];
    const step = (icon: LucideIconData, label: string, value: number | null, hint: string) =>
      ({ icon, label, value, hint, percent: value === null || !m.sent || label === 'Enviados' ? null : Math.round((value / m.sent) * 100) });
    return [
      step(LucideSend.icon, 'Enviados', m.sent, 'Correos que Nexo intentó enviar'),
      step(LucideInbox.icon, 'Entregados', m.delivered, 'El servidor de correo los aceptó'),
      step(LucideMailOpen.icon, 'Abiertos', m.opened, 'Aproximado: algunos programas de correo no cargan imágenes y otros las cargan solos'),
      step(LucideMousePointerClick.icon, 'Clic', m.clicked, m.clicked === null ? 'Este botón no abre una página de Nexo: no se puede medir' : 'Usaron el botón del correo'),
      step(LucideCircleCheck.icon, 'Activaron', m.activated, m.activated === null ? 'Solo se mide en las invitaciones' : 'Invitaciones que terminaron en una cuenta activa'),
    ];
  });

  protected readonly dialog = signal<'' | 'test' | 'versions' | 'server'>('');
  protected readonly testTo = linkedSignal(() => this.data()?.server.myEmail ?? '');
  protected readonly versions = rxResource({
    params: () => (this.dialog() === 'versions' ? { key: this.key(), version: this.template()?.current.version } : undefined),
    stream: ({ params }) => this.api.versions(params.key),
  });
  protected readonly busy = signal('');

  hasUnsavedChanges(): boolean {
    return this.dirty();
  }

  protected warnUnload(event: BeforeUnloadEvent): void {
    if (this.dirty()) event.preventDefault();
  }

  protected set(change: Partial<EmailContent>): void {
    this.draft.update((d) => d && { ...d, ...change });
  }

  protected type(field: TextField, event: Event): void {
    this.set({ [field]: (event.target as HTMLInputElement).value });
  }

  protected toggleBox(key: string, on: boolean): void {
    const chosen = this.draft()?.details ?? [];
    this.set({ details: (this.template()?.box ?? []).map((b) => b.key).filter((k) => (k === key ? on : chosen.includes(k))) });
  }

  protected remember(event: FocusEvent): void {
    const field = event.target as HTMLInputElement;
    if (field.matches('[data-vars]')) this.lastField = field;
  }

  /** Escribe el dato donde quedó el cursor; si aún no se ha tocado ningún campo, en el mensaje. */
  protected insert(name: string): void {
    const field = this.lastField?.isConnected ? this.lastField : this.bodyField()?.nativeElement;
    if (!field) return;
    const untouched = field !== this.lastField;
    const start = untouched ? field.value.length : (field.selectionStart ?? field.value.length);
    field.setRangeText(`{{${name}}}`, start, untouched ? start : (field.selectionEnd ?? start), 'end');
    field.dispatchEvent(new Event('input', { bubbles: true }));
    field.focus();
  }

  protected async select(key: string): Promise<void> {
    if (key === this.key() || !(await this.canDiscard())) return;
    this.lastField = null;
    this.key.set(key);
  }

  protected async original(): Promise<void> {
    await this.run('original', async () => {
      const versions = await firstValueFrom(this.api.versions(this.key()));
      this.draft.set(versions.at(-1)!.content);
      this.toaster.show(this.dirty() ? 'Volvió al texto original de Nexo · aún no está guardado' : 'Ya tienes el texto original.');
    });
  }

  protected async save(): Promise<void> {
    await this.run('save', async () => {
      this.apply(await firstValueFrom(this.api.save(this.key(), this.draft()!, this.template()!.current.version)));
      this.toaster.show('Plantilla guardada · los próximos envíos usan este texto');
    });
  }

  protected async restore(version: EmailVersion): Promise<void> {
    if (!(await this.canDiscard())) return;
    await this.run('restore', async () => {
      this.apply(await firstValueFrom(this.api.restore(this.key(), version.version, this.template()!.current.version)));
      this.dialog.set('');
      this.toaster.show(`Versión ${version.version} restaurada · los próximos envíos usan este texto`);
    });
  }

  protected async sendTest(): Promise<void> {
    await this.run('test', async () => {
      await firstValueFrom(this.api.test(this.key(), this.draft()!, this.sample(), this.testTo()));
      this.dialog.set('');
      this.toaster.show(this.data()?.server.test ? 'Prueba enviada · llegará a Mailpit mientras no haya servidor real' : `Prueba enviada a ${this.testTo()}`);
    });
  }

  /** El marco crece con el correo para que solo se desplace el panel. */
  protected fit(): void {
    const frame = this.frame()?.nativeElement;
    const page = frame?.contentDocument?.documentElement;
    if (!frame || !page) return;
    frame.style.height = '0';
    frame.style.height = `${page.scrollHeight}px`;
  }

  protected view(device: 'desktop' | 'mobile'): void {
    this.device.set(device);
    setTimeout(() => this.fit());
  }

  private apply(current: EmailVersion): void {
    this.draft.set(current.content);
    this.data.update((data) => data && { ...data, templates: data.templates.map((t) => (t.key === this.key() ? { ...t, current } : t)) });
    this.list.reload();
  }

  private async canDiscard(): Promise<boolean> {
    return !this.dirty() || (await this.dialogs.confirm({
      title: '¿Descartar los cambios?', message: 'Tienes cambios sin guardar en esta plantilla.', tone: 'warning', confirmText: 'Descartar', cancelText: 'Seguir editando',
    })) === 'confirm';
  }

  private async run(name: string, action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(name);
    try {
      await action();
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    } finally {
      this.busy.set('');
    }
  }
}
