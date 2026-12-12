import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { IntakeApi } from '../../api/service/intake-api';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, viewChild, effect, untracked, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SidebarData } from '../../layout/company/sidebar/sidebar-data';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideFlag, LucideMessageCircle, LucidePrinter, LucideDynamicIcon } from '@lucide/angular';
import { Observable, firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import type { DeliveryPayment, ServiceOrderDetail } from '../../interfaces/service';
import { ICONS } from '../../shared/icons';
import { NEXT_STEP_LABEL, PAYMENT_LABEL, SERVICE_FLOW, SERVICE_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { LoadError, Loading, Toaster } from '../../shared/ui';
import { ServiceTicket } from './service-ticket';
import { PickupReminderPreview, pickupReminderPresets, renderPickupReminder } from './pickup-reminder';
import { SettingsApi } from '../../api/settings';
import { ServiceApi } from '../../api/service';

const DAY = 86_400_000;

@Component({
  selector: 'nx-order-detail-page',
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon, DatePipe, CurrencyPipe, ServiceTicket, PickupReminderPreview],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './order-detail-page.html',
  styleUrls: ['./service-form.css', './order-budget.css', './order-detail.css'],
})
export class OrderDetailPage {
  private readonly confirm = inject(ConfirmDialogService);
  private readonly router = inject(Router);
  private readonly rail = viewChild<ElementRef<HTMLElement>>('rail');
  protected readonly manager = computed(() => ['CompanyOwner','CompanyAdmin','Supervisor'].includes(this.auth.workspace()?.role ?? ''));
  protected readonly printer = LucidePrinter.icon;
  protected readonly flag = LucideFlag.icon;
  protected readonly chat = LucideMessageCircle.icon;
  protected readonly editor = signal('');
  protected editValue = '';
  protected initials(name: string): string { return name.split(' ').slice(0,2).map(x => x[0]).join('').toUpperCase(); }
  protected shortIssue(text: string): string { return text.length > 65 ? text.slice(0,62) + '…' : text; }
  protected stepDate(o: ServiceOrderDetail, index: number): string | null {
    return o.statusChanges.filter(x => x.status === SERVICE_FLOW[index]).at(-1)?.at ?? null;
  }
  protected dueDays(date: string | null): number {
    return date ? Math.round((Date.parse(date) - Date.parse(new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Guayaquil' }).format(new Date()))) / DAY) : 0;
  }
  protected relative(date: string): string {
    const d = this.dueDays(date);
    return d === 0 ? 'hoy' : (d < 0 ? 'vencida hace ' : 'en ') + Math.abs(d) + (Math.abs(d) === 1 ? ' día' : ' días');
  }
  protected contact(o: ServiceOrderDetail): string {
    const phone = this.callNumber().replace(/^\+/, '').replace(/^0/, '593');
    return phone ? 'https://wa.me/' + phone : o.customer.email ? 'mailto:' + o.customer.email : '';
  }
  protected openEdit(title: string, o: ServiceOrderDetail): void {
    this.editValue = title === 'Reasignar técnico' ? o.technician.id : title === 'Cambiar prioridad' ? o.priority :
      title === 'Cambiar fecha prometida' ? o.promised ?? '' : '';
    this.editor.set(title);
  }
  protected async applyEdit(o: ServiceOrderDetail): Promise<void> {
    const title = this.editor();
    const field = title === 'Reasignar técnico' ? 'technician' : title === 'Cambiar prioridad' ? 'priority' :
      title === 'Cambiar fecha prometida' ? 'promise' : 'cancel';
    if (field === 'cancel' && await this.confirm.confirm({ title: '¿Cancelar ' + o.code + '?', message: this.editValue, tone: 'danger', confirmText: 'Cancelar orden' }) !== 'confirm') return;
    if (await this.act(() => this.api.schedule(o.id, { revision: o.revision, [field]: this.editValue }), 'Orden actualizada.')) this.editor.set('');
  }
  protected async duplicate(o: ServiceOrderDetail, warranty = false): Promise<void> {
    if (await this.confirm.confirm({ title: warranty ? 'Abrir por garantía' : 'Duplicar orden', message: 'Se creará una orden recibida con el mismo cliente y equipo.', tone: 'info', confirmText: 'Crear orden' }) !== 'confirm') return;
    this.busy.set(true);
    try {
      const result = await firstValueFrom(this.api.receive({
        customerId: o.customer.id, newCustomer: null, deviceType: o.deviceType, brand: o.brand, model: o.model, serialNumber: o.serialNumber,
        accessories: o.accessories, condition: o.condition, reportedIssue: o.reportedIssue, technicianId: o.technician.id,
        estimatedCost: null, advancePaid: null, advanceMethod: null, observations: (warranty ? 'Garantía de ' : 'Duplicada de ') + o.code,
      }));
      await this.router.navigate(['/app/servicio/ordenes', result.id]);
    } catch (e) { this.toaster.show((e as ApiError).message, 'err'); }
    finally { this.busy.set(false); }
  }

  protected readonly auth = inject(AuthStore);
  private readonly intake = inject(IntakeApi);
  protected readonly objectKeys = Object.keys;
  protected readonly secretsOrder = signal('');
  protected readonly secrets = rxResource({
    params: () => this.secretsOrder() || undefined,
    stream: ({ params }) => this.intake.secrets(params),
  });
  private readonly api = inject(ServiceApi);
  private readonly settings = inject(SettingsApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly status = SERVICE_STATUS;
  protected readonly nextLabel = NEXT_STEP_LABEL;
  protected readonly paymentLabel = PAYMENT_LABEL;
  protected readonly payments = Object.keys(PAYMENT_LABEL) as DeliveryPayment[];
  protected readonly stepNames = ['Recibido','Diagnóstico','Aprobación','Reparación','Listo','Entregado'];

  readonly imprimir = input<string>();
  readonly recordar = input<string>();
  readonly presupuesto = input<string>();
  readonly llamar = input<string>();
  protected readonly callNumber = computed(() => {
    const phone = this.order.hasValue() ? this.order.value().customer.phone : null;
    return phone?.replace(/[^+\d]/g, '') || '';
  });
  protected readonly approvalReminder = linkedSignal(() => this.presupuesto() === 'true' && this.auth.can('Service', 'Edit'));
  protected readonly reminderOpen = linkedSignal(() => this.recordar() === 'true' && this.auth.can('Service', 'Edit'));
  protected readonly ticketOpen = linkedSignal(() => this.imprimir() === '1');
  protected readonly printProfile = rxResource({
    params: () => (this.ticketOpen() || this.reminderOpen()) ? this.auth.workspace()?.id : undefined,
    stream: () => this.settings.printProfile(),
  });
  readonly id = input.required<string>();
  protected readonly order = rxResource({ params: () => this.id(), stream: ({ params }) => this.api.order(params) });
  constructor() {
    effect(() => {
      const el = this.rail()?.nativeElement;
      const index = this.stepIndex();
      if (el) requestAnimationFrame(() => {
        const current = el.children[index] as HTMLElement | undefined;
        if (current && el.scrollWidth > el.clientWidth)
          el.scrollLeft += current.getBoundingClientRect().left - el.getBoundingClientRect().left + (current.offsetWidth - el.clientWidth) / 2;
      });
    });
    const sidebar = inject(SidebarData);
    effect(() => {
      if (this.secrets.hasValue()) untracked(() => this.order.reload());
    });
    effect(() => {
      if (!this.order.hasValue()) return;
      const item = this.order.value();
      const route = '/app/servicio/ordenes/' + this.id();
      untracked(() => sidebar.remember({ route, label: item.code + ' · ' + [item.brand, item.model].filter(Boolean).join(' ') }));
    });
  }
  protected readonly pickupMessage = computed(() => {
    if (!this.printProfile.hasValue() || !this.order.hasValue()) return null;
    const profile = this.printProfile.value();
    const order = this.order.value();
    const template = profile.technical?.reminder ?? pickupReminderPresets.friendly;
    const values = {
      cliente: order.customer.name,
      equipo: [order.deviceType, order.brand, order.model].filter(Boolean).join(' '),
      orden: order.code,
      empresa: profile.name,
    };
    return { profile, subject: renderPickupReminder(template.subject, values), body: renderPickupReminder(template.body, values) };
  });
  protected readonly options = rxResource({
    params: () => this.order.value() && this.canEdit() ? true : undefined,
    stream: () => this.api.options(),
  });

  protected readonly canEdit = computed(() => this.auth.can('Service', 'Edit'));
  protected readonly stage = computed(() => this.order.hasValue() ? this.order.value().status : null);
  protected readonly closed = computed(() => this.stage() === 'Delivered' || !!this.order.value()?.cancellationReason);
  protected readonly editDiagnosis = computed(() =>
    this.canEdit() && (this.stage() === 'Diagnosing' || this.stage() === 'PendingApproval'),
  );
  protected readonly editRepair = computed(() => this.canEdit() && this.stage() === 'Repairing');
  protected readonly stepIndex = computed(() => SERVICE_FLOW.indexOf(this.order.value()?.status ?? 'Received'));
  protected readonly days = computed(() => {
    const o = this.order.value();
    if (!o) return 0;
    const end = o.deliveredAt ? new Date(o.deliveredAt).getTime() : Date.now();
    return Math.max(0, Math.round((end - new Date(o.receivedAt).getTime()) / DAY));
  });
  protected visibility: 'Interna' | 'VisibleAlCliente' = 'Interna';

  /** Borrador editable del diagnóstico; se reinicia cuando llega una versión nueva de la orden. */
  protected readonly work = linkedSignal(() => {
    const o = this.order.value();
    return { diagnosis: o?.diagnosis ?? '', workPerformed: o?.workPerformed ?? '', serviceCost: o?.serviceCost ?? 0 };
  });
  protected note = '';
  protected readonly adding = signal(false);
  protected readonly money = (value: number) => '$' + value.toLocaleString('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  protected partType = 'stock';
  protected description = '';
  protected price: number | null = null;
  protected partId = '';
  protected partQty = 1;
  protected readonly busy = signal(false);

  // Entrega en dos pasos: requisitos + quién retira, luego confirmación.
  protected readonly deliveryStep = signal<0 | 1 | 2>(0);
  protected readonly deliveryError = signal<string | null>(null);
  protected delivery = { checks: new Set<string>(), receiverName: '', receiverIdNumber: '', payment: 'PaidAtCashier' as DeliveryPayment, note: '' };

  protected updateWork(field: 'diagnosis' | 'workPerformed' | 'serviceCost', value: string | number): void {
    this.work.update((w) => ({ ...w, [field]: field === 'serviceCost' ? Number(value) || 0 : value }));
  }

  protected async saveWork(silent = false): Promise<boolean> {
    const o = this.order.value()!;
    return this.act(() => this.api.saveWork(o.id, this.work()), silent ? null : 'Diagnóstico y trabajo guardados.');
  }

  protected async advance(o: ServiceOrderDetail): Promise<void> {
    if (!o.nextStatus) return;
    const w = this.work();
    if (w.diagnosis !== o.diagnosis || w.workPerformed !== o.workPerformed || w.serviceCost !== o.serviceCost) {
      if (!(await this.saveWork(true))) return;
    }
    await this.act(() => this.api.advance(o.id, o.nextStatus!), `Estado actualizado: ${SERVICE_STATUS[o.nextStatus].label}.`);
  }

  protected async addNote(): Promise<void> {
    if (!this.note.trim()) return;
    if (await this.act(() => this.api.addNote(this.order.value()!.id, this.note, this.visibility), 'Nota agregada.')) {
      this.note = '';
      this.visibility = 'Interna';
    }
  }

  protected async addPart(): Promise<void> {
    const stock = this.partType === 'stock';
    if (await this.act(() => this.api.addPart(this.id(), {
      productId: stock ? this.partId : null, quantity: this.partQty, description: stock ? '' : this.description,
      unitPrice: this.price, labor: this.partType === 'labor',
    }), 'Línea agregada.')) {
      this.adding.set(false);
      this.description = this.partId = '';
      this.price = null;
      this.partQty = 1;
    }
  }

  protected changePart(id: string, install: boolean): void {
    void this.act(() => this.api.addPart(this.id(), { quantity: 1, ...(install ? { step: id } : { remove: id }) }),
      install ? 'Repuesto descontado.' : 'Línea retirada.');
  }

  protected async attach(input: HTMLInputElement): Promise<void> {
    const files = [...(input.files ?? [])];
    for (const file of files) await this.act(() => this.api.addAttachment(this.order.value()!.id, file.name), null);
    if (files.length) this.toaster.show(`${files.length} archivo(s) registrados en la orden.`);
    input.value = '';
  }

  protected async sendApprovalReminder(order: ServiceOrderDetail): Promise<void> {
    if (await this.act(() => this.api.sendApprovalReminder(order.id), 'Recordatorio de aprobaci?n enviado.')) {
      this.approvalReminder.set(false);
    }
  }

  protected async sendPickupReminder(order: ServiceOrderDetail): Promise<void> {
    if (this.busy() || !order.customer.email) return;
    if (await this.act(() => this.api.sendPickupReminder(order.id), 'Recordatorio enviado al cliente.')) {
      this.reminderOpen.set(false);
    }
  }

  protected async copyPickupReminder(): Promise<void> {
    const message = this.pickupMessage();
    if (!message) return;
    const address = [message.profile.address, message.profile.city].filter(Boolean).join(' · ');
    const signature = [message.profile.name, address, message.profile.phone].filter(Boolean).join('\n');
    const text = `*${message.subject}*\n\n${message.body}\n\n${signature}`;
    try {
      await navigator.clipboard.writeText(text);
      this.toaster.show('Mensaje copiado para WhatsApp.');
    } catch {
      this.toaster.show('No pudimos copiar el mensaje. Puedes seleccionar el texto de la vista previa.', 'err');
    }
  }

  protected openDelivery(o: ServiceOrderDetail): void {
    this.delivery = {
      checks: new Set(o.requirements.filter((r) => r.done).map((r) => r.key)),
      receiverName: '',
      receiverIdNumber: '',
      payment: 'PaidAtCashier',
      note: '',
    };
    this.deliveryError.set(null);
    this.deliveryStep.set(1);
  }

  protected toggleCheck(key: string, checked: boolean): void {
    if (checked) this.delivery.checks.add(key);
    else this.delivery.checks.delete(key);
  }

  protected reviewDelivery(o: ServiceOrderDetail): void {
    const missing = o.requirements.filter((r) => !this.delivery.checks.has(r.key)).map((r) => r.title);
    if (missing.length) return this.deliveryError.set(`Falta: ${missing.join(', ')}.`);
    if (!this.delivery.receiverName.trim() || !/^[0-9]{10}$/.test(this.delivery.receiverIdNumber))
      return this.deliveryError.set('Ingresa nombre y cédula (10 dígitos) de quien retira.');
    this.deliveryError.set(null);
    this.deliveryStep.set(2);
  }

  protected async deliver(o: ServiceOrderDetail): Promise<void> {
    const d = this.delivery;
    const ok = await this.act(
      () => this.api.deliver(o.id, { checkedKeys: [...d.checks], receiverName: d.receiverName, receiverIdNumber: d.receiverIdNumber, payment: d.payment, note: d.note || null }),
      `${o.code} entregado. Quedó registrado a tu nombre.`,
      (message) => {
        this.deliveryError.set(message);
        this.deliveryStep.set(1);
      },
    );
    if (ok) this.deliveryStep.set(0);
  }

  private async act(call: () => Observable<void>, success: string | null, onError?: (message: string) => void): Promise<boolean> {
    this.busy.set(true);
    try {
      await firstValueFrom(call(), { defaultValue: undefined });
      if (success) this.toaster.show(success);
      this.order.reload();
      return true;
    } catch (e) {
      const message = (e as ApiError).message;
      if (onError) onError(message);
      else this.toaster.show(message, 'err');
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}


