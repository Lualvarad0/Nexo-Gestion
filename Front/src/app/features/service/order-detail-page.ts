import { ResponsiveTable } from '../../shared/responsive';
import { WhatsAppConsent } from '../customers/whatsapp-consent';
import { CustomerFlow } from '../customers/customer-quick';
import { contactNumber } from '../../shared/contact-number';
import { HostListener } from '@angular/core';
import { orderMoney, readAmount } from './order-format';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { IntakeApi } from '../../api/service/intake-api';
import { Dialog, DialogRef } from '@angular/cdk/dialog';
import { TemplateRef } from '@angular/core';
import { DatePipe } from '@angular/common';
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
import { DateField } from '../../shared/date';

const DAY = 86_400_000;

@Component({
  selector: 'nx-order-detail-page',
  imports: [DateField, ResponsiveTable, WhatsAppConsent, CdkMenu, CdkMenuItem, CdkMenuTrigger, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon, DatePipe, ServiceTicket, PickupReminderPreview],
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
  protected age(at: string): number { return (Date.now() - Date.parse(at)) / DAY; }
  protected ago(at: string): string {
    const days = Math.floor(this.age(at));
    if (days > 0) return days === 1 ? 'hace 1 día' : 'hace ' + days + ' días';
    const minutes = Math.floor(this.age(at) * 1440);
    if (minutes < 1) return 'ahora';
    if (minutes < 60) return minutes === 1 ? 'hace 1 minuto' : 'hace ' + minutes + ' minutos';
    const hours = Math.floor(minutes / 60);
    return hours === 1 ? 'hace 1 hora' : 'hace ' + hours + ' horas';
  }
  protected stepDate(o: ServiceOrderDetail, index: number): string | null {
    return o.statusChanges.filter(x => x.status === SERVICE_FLOW[index]).at(-1)?.at ?? null;
  }
  protected dueDays(date: string | null): number {
    return date ? Math.round((Date.parse(date) - Date.parse(new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Guayaquil' }).format(new Date()))) / DAY) : 0;
  }
  protected warrantyDays(o: ServiceOrderDetail): number {
    if (!o.deliveredAt || !o.warrantyUntil) return 0;
    const start = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Guayaquil' }).format(new Date(o.deliveredAt));
    return Math.round((Date.parse(o.warrantyUntil) - Date.parse(start)) / DAY);
  }
  protected relative(date: string): string {
    const d = this.dueDays(date);
    return d === 0 ? 'hoy' : (d < 0 ? 'vencida hace ' : 'en ') + Math.abs(d) + (Math.abs(d) === 1 ? ' día' : ' días');
  }
  protected manualLink(body: string, phone?: string): string {
    return 'https://wa.me/' + (phone || this.callNumber()).replace(/^\+/, '').replace(/^0/, '593') + '?text=' + encodeURIComponent(body);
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
  protected readonly callDialog = signal(false);
  private pendingCall = '';
  protected calling() {
    if (this.canEdit() || this.canDeliver()) this.pendingCall = this.id();
  }
  @HostListener('window:focus')
  @HostListener('document:visibilitychange')
  protected returned() {
    if (!document.hidden && this.pendingCall) {
      this.callDialog.set(this.pendingCall === this.id());
      this.pendingCall = '';
    }
  }
  protected async registerCall(result: string) {
    if (await this.act(() => this.api.callOutcome(this.id(),result), 'Llamada registrada.')) this.callDialog.set(false);
  }
  protected readonly callNumber = computed(() => {
    const phone = this.order.hasValue() ? this.order.value().customer.phone : null;
    return contactNumber(phone);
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
  private readonly dialog = inject(Dialog);
  private readonly viewer = viewChild<TemplateRef<unknown>>('viewer');
  private photoDialog?: DialogRef<unknown>;
  protected readonly images = signal<Record<string,string>>({});
  protected readonly photoIndex = signal(0);
  protected readonly historyOpen = signal(false);
  protected readonly expanded = signal(0);
  protected paymentSummary(o: ServiceOrderDetail): string {
    const paid = o.previous.filter(x => x.paymentState === 'Pagada').length;
    return paid === o.previous.length ? (paid === 1 ? 'pagada' : 'todas pagadas') : paid + (paid === 1 ? ' pagada' : ' pagadas');
  }
  protected openVersion(number: number): void {
    this.expanded.set(number);
    requestAnimationFrame(() => document.getElementById('version-'+number)?.scrollIntoView({block:'center'}));
  }
  protected slide(delta: number): void {
    const length = this.order.value()?.photos.length ?? 0;
    if (length) this.photoIndex.update(i => (i + delta + length) % length);
  }
  protected closePhoto(): void { this.photoDialog?.close(); }
  protected showPhoto(index: number): void {
    const tpl = this.viewer();
    if (!tpl) return;
    this.photoIndex.set(index);
    this.photoDialog = this.dialog.open(tpl, { ariaLabel:'Fotos de recepción', maxWidth:'96vw', maxHeight:'94vh' });
    this.photoDialog.keydownEvents.subscribe(e => {
      if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
        e.preventDefault();
        this.slide(e.key === 'ArrowLeft' ? -1 : 1);
      }
    });
  }
  protected readonly manualNotice = computed(() => this.order.value()?.activity.some(event =>
    !!event.manual || event.kind === 'Visita · WhatsApp manual'));
  private readonly outdated = signal(false);

  constructor() {
    effect(() => {
      if (!this.outdated() || this.order.isLoading()) return;
      this.outdated.set(false);
      this.order.reload();
    });
    effect(cleanup => {
      if (!this.order.hasValue() || !this.order.value().noticePending || this.order.isLoading()) return;
      const timer = setTimeout(() => this.order.reload(), 8000);
      cleanup(() => clearTimeout(timer));
    });
    effect(() => {
      this.id();
      this.secretsOrder.set('');
      this.expanded.set(0);
      this.historyOpen.set(false);
      this.adding.set(false);
      this.rejecting.set(false);
      this.note = '';
    });
    effect(cleanup => {
      const o = this.order.value();
      this.images.set({});
      if (!o) return;
      const urls: string[] = [];
      const requests = o.photos.map(photo => this.intake.photo(o.id,photo.id).subscribe({
        next: blob => {
          const url = URL.createObjectURL(blob);
          urls.push(url);
          this.images.update(images => ({...images,[photo.id]:url}));
        },
        error: () => this.toaster.show('No se pudo abrir la foto de recepción.', 'err'),
      }));
      cleanup(() => {
        this.closePhoto();
        requests.forEach(request => request.unsubscribe());
        urls.forEach(url => URL.revokeObjectURL(url));
      });
    });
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

  protected readonly canDeliver = computed(() => this.auth.can('Service', 'Deliver'));
  protected readonly priceLines = computed(() => {
    const o = this.order.value();
    return !!o?.canEditLines && (this.auth.workspace()?.role !== 'Technician' || o.quoteState === 'Borrador');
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
  protected readonly work = linkedSignal<ServiceOrderDetail | undefined, { diagnosis: string; workPerformed: string; serviceCost: number }>({
    source: () => this.order.value(),
    computation: (o, previous) => {
      const draft = previous?.source?.id === o?.id && previous?.source?.status === o?.status ? previous?.value : null;
      return { diagnosis: draft?.diagnosis ?? o?.diagnosis ?? '', workPerformed: draft?.workPerformed ?? o?.workPerformed ?? '', serviceCost: o?.serviceCost ?? 0 };
    },
  });
  protected note = '';
  protected readonly adding = signal(false);
  protected readonly money = orderMoney;
  protected readonly readAmount = readAmount;
  protected displayAmount(value: number): string { return Number.isFinite(value) ? orderMoney(value) : ''; }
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

  protected readonly stageTitles = ['Equipo recibido','Diagnóstico','Esperando que el cliente apruebe','En reparación','Listo para entregar','Entregado'];
  protected readonly tech = linkedSignal(() => this.order.value()?.technician.id ?? '');
  protected readonly promise = linkedSignal(() => this.order.value()?.promised ?? '');
  protected readonly method = linkedSignal(() => this.order.value()?.paymentMethods[0] ?? '');
  protected readonly amount = linkedSignal(() => this.order.value()?.totals.balance ?? 0);
  protected readonly signed = linkedSignal(() => { this.id(); return false; });
  protected readonly rejecting = signal(false);
  protected reason = '';
  private signature = '';

  protected async start(o: ServiceOrderDetail): Promise<void> {
    if (await this.act(() => this.api.schedule(o.id, { revision:o.revision, technician:this.tech(), promise:this.promise() }), null))
      await this.act(() => this.api.advance(o.id,'Diagnosing'), 'Diagnóstico iniciado.');
  }
  protected async approve(o: ServiceOrderDetail): Promise<void> {
    if (o.quoteState !== 'Aprobado' && await this.confirm.confirm({ title:'Registrar aprobación', message:'Confirma que el cliente aceptó el presupuesto de ' + this.money(o.totals.total) + '.', tone:'info', confirmText:'Confirmar aprobación' }) !== 'confirm') return;
    await this.advance(o, true);
  }
  protected async reject(o: ServiceOrderDetail): Promise<void> {
    if (await this.act(() => this.api.advance(o.id,'ReadyForDelivery',{reject:this.reason, revision:o.revision}), 'Listo para devolución.')) {
      this.rejecting.set(false);
      this.reason = '';
    }
  }
  protected waiting(o: ServiceOrderDetail): void {
    void this.act(() => this.api.advance(o.id,'Repairing',{waiting:!o.waitingForParts,revision:o.revision}), 'Estado actualizado.');
  }
  protected stepDone(o: ServiceOrderDetail,p: ServiceOrderDetail['parts'][number]): boolean {
    return p.productId ? p.confirmed : o.steps.includes(p.id.replaceAll('-',''));
  }
  protected completed(o: ServiceOrderDetail): number {
    return o.parts.filter(p => this.stepDone(o,p)).length + Number(o.steps.includes('final-test'));
  }
  protected ready(o: ServiceOrderDetail): boolean {
    return !o.waitingForParts && o.steps.includes('final-test') && !o.parts.some(p => p.productId && !p.confirmed);
  }
  protected toggleRepair(o: ServiceOrderDetail,p: ServiceOrderDetail['parts'][number],event: Event): void {
    if (p.productId) {
      (event.target as HTMLInputElement).checked = p.confirmed;
      this.changePart(p.id,true);
    } else this.checkStep(o,p.id.replaceAll('-',''),event);
  }
  protected checkStep(o: ServiceOrderDetail,key: string,event: Event): void {
    const input = event.target as HTMLInputElement;
    const done = input.checked;
    input.checked = !done;
    void this.act(() => this.api.setCheck(o.id,key,done), null);
  }
  protected sign(canvas: HTMLCanvasElement, e: PointerEvent, start: boolean): void {
    if (!start && !canvas.hasPointerCapture(e.pointerId)) return;
    const rect = canvas.getBoundingClientRect();
    const x = (e.clientX - rect.left)*canvas.width/rect.width;
    const y = (e.clientY - rect.top)*canvas.height/rect.height;
    const ctx = canvas.getContext('2d')!;
    if (start) {
      canvas.setPointerCapture(e.pointerId);
      ctx.lineWidth = 3; ctx.lineCap = 'round'; ctx.beginPath(); ctx.moveTo(x,y);
    } else { ctx.lineTo(x,y); ctx.stroke(); this.signed.set(true); }
  }
  protected clearSignature(canvas: HTMLCanvasElement): void {
    canvas.getContext('2d')?.clearRect(0,0,canvas.width,canvas.height);
    this.signed.set(false);
  }
  protected async beginDelivery(o: ServiceOrderDetail, pad: HTMLCanvasElement, paid: boolean): Promise<void> {
    if (!paid && await this.confirm.confirm({title:'¿Entregar sin cobrar?',message:'Quedará un saldo de ' + this.money(o.totals.balance) + '.',tone:'warning',confirmText:'Entregar sin cobrar'}) !== 'confirm') return;
    const customer = await this.customerFlow.complete(o.customer.id);
    if(customer==='cancel') return;
    this.signature = pad.toDataURL('image/png').split(',')[1];
    this.openDelivery(o);
    this.delivery.payment = paid ? 'PaidAtCashier' : 'SupervisorAuthorized';
    this.delivery.receiverName = o.customer.name;
    const number = typeof customer==='object' ? customer.idNumber : o.customer.idNumber;
    this.delivery.receiverIdNumber = number.length===10 ? number : '';
  }
  protected printDelivery(o: ServiceOrderDetail): void {
    const win = window.open('','_blank');
    if (!win) return;
    win.opener = null;
    win.document.title = 'Comprobante de entrega ' + o.code;
    win.document.body.style.cssText = 'font:16px system-ui;margin:48px;color:#14213d';
    for (const text of [this.auth.workspace()?.name,win.document.title,o.deviceType+' '+o.brand+' '+o.model,
      'Serie · '+o.serialNumber, 'Cliente · '+o.customer.name,'Retiró · '+o.receiverName,
      'Entrega · '+new Date(o.deliveredAt!).toLocaleDateString('es-EC'),o.workPerformed,
      'Total · '+this.money(o.totals.total),'Saldo · '+this.money(o.totals.balance),
      o.method ?? this.paymentLabel[o.payment!],o.warrantyUntil ? 'Garantía hasta '+o.warrantyUntil : '']) {
      const row = win.document.createElement('p');
      row.textContent = text ?? '';
      win.document.body.append(row);
    }
    win.print();
  }
  protected async advance(o: ServiceOrderDetail, approve = false): Promise<void> {
    if (!o.nextStatus) return;
    const w = this.work();
    const changed = w.diagnosis !== o.diagnosis || w.workPerformed !== o.workPerformed;
    if (changed && !(await this.saveWork(true))) return;
    await this.act(() => this.api.advance(o.id, o.nextStatus!, {approve, revision:changed ? undefined : o.revision}), 'Etapa actualizada.');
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
    if (await this.act(() => this.api.sendApprovalReminder(order.id), 'Recordatorio de aprobación enviado.')) {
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
    this.delivery.receiverName = this.delivery.receiverName.trim() || o.customer.name;
    if (!/^[0-9]{10}$/.test(this.delivery.receiverIdNumber))
      return this.deliveryError.set('Ingresa nombre y cédula (10 dígitos) de quien retira.');
    this.deliveryError.set(null);
    this.deliveryStep.set(2);
  }

  private readonly customerFlow=inject(CustomerFlow);
  protected async deliver(o: ServiceOrderDetail): Promise<void> {

    const d = this.delivery;
    const ok = await this.act(
      () => this.api.deliver(o.id, { checkedKeys: [...d.checks], method:this.method(), amount:d.payment === 'PaidAtCashier' ? this.amount() : 0, signature:this.signature, receiverName: d.receiverName, receiverIdNumber: d.receiverIdNumber, payment: d.payment, note: d.note || null }),
      `${o.code} entregado. Quedó registrado a tu nombre.`,
      (message) => {
        this.deliveryError.set(message);
        this.deliveryStep.set(1);
      },
    );
    if (ok) this.deliveryStep.set(0);
  }

  /** Con una consulta en curso no se puede pedir otra, y esa puede traer la orden de antes del cambio: se repite al terminar. */
  private refresh(): void {
    if (!this.order.reload()) this.outdated.set(true);
  }

  private async act(call: () => Observable<void>, success: string | null, onError?: (message: string) => void): Promise<boolean> {
    this.busy.set(true);
    try {
      await firstValueFrom(call(), { defaultValue: undefined });
      if (success) this.toaster.show(success);
      this.refresh();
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


