import { CustomerVerification } from '../customers/customer-verification';
import { CurrencyPipe, DatePipe, NgTemplateOutlet, isPlatformBrowser } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { CdkDrag, CdkDragHandle, CdkDropList, moveItemInArray, type CdkDragDrop } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, PLATFORM_ID, afterNextRender,
  computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormRecord, NonNullableFormBuilder, ReactiveFormsModule, Validators, type ValidatorFn } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideBatteryCharging, LucideDynamicIcon, LucideLaptop, LucideMonitor, LucidePrinter,
  LucideRouter, LucideSmartphone, LucideEyeOff } from '@lucide/angular';
import { firstValueFrom, map, switchMap, timer } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { IntakeApi, IntakeError, type IntakeCreated, type IntakeCustomer, type IntakePower,
  type IntakePriority, type IntakeType, type ReceiptFormat } from '../../api/service/intake-api';
import { ICONS } from '../../shared/icons';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import type { HasUnsavedChanges } from '../../shared/unsaved-changes.guard';
import { Modal } from '../../shared/modal';
import { decimalAmount, deliveryDate, dynamicControls, pendingBalance, PHOTO_LABELS,
  preparePhoto, publicFields, validEcuadorDocument, type PhotoLabel } from './intake-form';

interface Photo { id: string; file: Blob; name: string; preview: string | null; label: PhotoLabel }
interface Outcome { order: IntakeCreated; customer: string; equipment: string; technician: string; photos: number }
const ISSUE_MIN = 10;
const MAX_PHOTOS = 8;
const TYPE_ICONS = {
  laptop: LucideLaptop.icon, monitor: LucideMonitor.icon, printer: LucidePrinter.icon,
  router: LucideRouter.icon, battery: LucideBatteryCharging.icon, smartphone: LucideSmartphone.icon, box: ICONS.box,
};
const moneyForm = Validators.pattern(/^\d+(?:[.,]\d{1,2})?$/);
const trimmedIssue: ValidatorFn = control => String(control.value).trim().length < ISSUE_MIN ? { issue: true } : null;

@Component({
  selector: 'nx-reception-page',
  imports: [CustomerVerification, ReactiveFormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe, NgTemplateOutlet, Modal, CdkDropList, CdkDrag, CdkDragHandle],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reception-page.html',
  styleUrls: ['./service-form.css', './reception-page.css'],
  host: { '(window:beforeunload)': 'beforeUnload($event)' },
})
export class ReceptionPage implements HasUnsavedChanges {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(IntakeApi);
  private readonly router = inject(Router);
  private readonly dialogs = inject(ConfirmDialogService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly injector = inject(Injector);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly signatureCanvas = viewChild<ElementRef<HTMLCanvasElement>>('signatureCanvas');
  readonly clienteId = input<string>();
  readonly cliente = input<string>();
  readonly serie = input<string>();
  protected readonly now = new Date();
  protected readonly icons = { ...ICONS, eyeOff: LucideEyeOff.icon };
  protected readonly photoLabels = PHOTO_LABELS;
  protected readonly powers: { id: IntakePower; label: string; tone: string }[] = [
    { id: 'Si', label: 'Sí enciende', tone: 'green' }, { id: 'No', label: 'No enciende', tone: 'red' },
    { id: 'NoProbado', label: 'No se probó', tone: 'amber' },
  ];

  protected readonly form = this.fb.group({
    clienteId: this.fb.control('', Validators.required),
    tipoEquipoId: this.fb.control('', Validators.required),
    marca: this.fb.control('', Validators.maxLength(60)),
    modelo: this.fb.control('', Validators.maxLength(80)),
    serie: this.fb.control('', Validators.maxLength(60)),
    campos: new FormRecord<FormControl<string>>({}),
    enciendeAlRecibir: this.fb.control<IntakePower>('NoProbado'),
    accesorios: this.fb.control<string[]>([]),
    danosVisibles: this.fb.control<string[]>([]),
    estadoFisico: this.fb.control('', Validators.maxLength(500)),
    fallaReportada: this.fb.control('', [trimmedIssue, Validators.maxLength(1000)]),
    tecnicoId: this.fb.control('', Validators.required),
    fechaEntregaEstimada: this.fb.control('', Validators.required),
    prioridad: this.fb.control<IntakePriority>('Normal'),
    valorEstimado: this.fb.control('', moneyForm),
    abono: this.fb.control('', moneyForm),
    formaPago: this.fb.control(''),
    cancelado: this.fb.control(false),
    observaciones: this.fb.control('', Validators.maxLength(1000)),
  });

  private readonly raw = toSignal(this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() });
  protected readonly snapshot = this.raw;
  private readonly company = computed(() => this.auth.workspace()?.id);
  private readonly prefillId = computed(() => this.clienteId() || this.cliente());
  protected readonly catalog = rxResource({ params: this.company, stream: () => this.api.catalog() });
  protected readonly nextCode = rxResource({ params: this.company, stream: () => this.api.next() });
  protected readonly config = computed(() => this.catalog.hasValue() ? this.catalog.value() : null);
  protected readonly selectedType = computed(() => this.config()?.tipos.find(type => type.id === this.raw().tipoEquipoId));
  protected readonly selectedTech = computed(() => this.config()?.tecnicos.find(tech => tech.id === this.raw().tecnicoId)?.name ?? '');
  protected readonly balance = computed(() => pendingBalance(this.raw().valorEstimado, this.raw().abono, this.raw().cancelado));

  protected readonly customerText = signal('');
  protected readonly customer = signal<IntakeCustomer | null>(null);
  protected readonly showCustomers = signal(false);
  protected readonly selectedOption = signal(0);
  protected readonly clientMatches = rxResource({
    params: () => this.showCustomers() && this.customerText().trim().length >= 2 ? this.customerText().trim() : undefined,
    stream: ({ params }) => timer(300).pipe(switchMap(() => this.api.clients(params))),
  });
  protected readonly matches = computed(() => this.clientMatches.hasValue() ? this.clientMatches.value() : []);
  private readonly customerLookup = rxResource({
    params: () => this.raw().clienteId || this.prefillId(),
    stream: ({ params }) => this.api.client(params),
  });

  private readonly immediateHistory = signal('');
  protected readonly history = rxResource({
    params: () => {
      const serie = this.raw().serie.trim();
      return serie ? { serie, immediate: serie === this.immediateHistory() } : undefined;
    },
    stream: ({ params }) => timer(params.immediate ? 0 : 500).pipe(switchMap(() => this.api.history(params.serie))),
  });
  protected readonly reveal = signal<string[]>([]);
  protected readonly customAccessory = signal(false);
  protected readonly customDamage = signal(false);
  protected readonly photos = signal<Photo[]>([]);
  protected readonly processingPhotos = signal(false);
  protected readonly photoError = signal('');
  protected readonly print = signal(true);
  protected readonly whatsApp = signal(true);
  protected readonly askSignature = signal(false);
  protected readonly signatureOpen = signal(false);
  protected readonly signed = signal(false);
  protected readonly receiptFormat = signal<ReceiptFormat>('a5');
  private signature: Blob | null = null;
  private pointer: number | null = null;
  private destroyed = false;

  protected readonly quickOpen = signal(false);
  protected readonly quick = this.fb.group({
    nombre: this.fb.control('', Validators.required),
    identificacion: this.fb.control('', control => validEcuadorDocument(control.value) ? null : { document: true }),
    telefono: this.fb.control(''),
  });
  protected readonly quickBusy = signal(false);
  protected readonly quickError = signal('');
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly progress = signal(0);
  protected readonly error = signal('');
  protected readonly serverErrors = signal<Record<string, string[]>>({});
  protected readonly outcome = signal<Outcome | null>(null);
  private submissionId = this.uuid();
  protected readonly dirty = signal(false);
  private draftTimer: ReturnType<typeof setTimeout> | undefined;
  private readonly storageKey = computed(() => this.company() && this.auth.user()?.id
    ? `nexo.intake.${this.company()}.${this.auth.user()?.id}` : '');
  protected readonly draft = signal<ReturnType<typeof this.form.getRawValue> | null>(null);
  private readonly draftSavedAt = signal<number | null>(null);
  protected readonly draftAge = computed(() => {
    const savedAt = this.draftSavedAt();
    if (savedAt === null) return 'guardado anteriormente';
    const minutes = Math.max(0, Math.floor((Date.now() - savedAt) / 60_000));
    if (!minutes) return 'de hace menos de un minuto';
    const elapsed = new Intl.RelativeTimeFormat('es-EC', { numeric: 'always' });
    if (minutes < 60) return 'de ' + elapsed.format(-minutes, 'minute');
    if (minutes < 1440) return 'de ' + elapsed.format(-Math.floor(minutes / 60), 'hour');
    return 'de ' + elapsed.format(-Math.floor(minutes / 1440), 'day');
  });

  constructor() {
    let configured = '';
    let seriesLoaded = false;
    effect(() => {
      const config = this.config();
      const company = this.company();
      if (!config || !company || company === configured) return;
      configured = company;
      untracked(() => {
        if (!this.form.controls.tipoEquipoId.value && config.tipos[0]) this.setType(config.tipos[0]);
        if (!this.form.controls.tecnicoId.value) {
          this.form.controls.tecnicoId.setValue(config.tecnicos.find(tech => tech.id === this.auth.user()?.id)?.id ?? '');
        }
        if (!this.form.controls.fechaEntregaEstimada.value)
          this.form.controls.fechaEntregaEstimada.setValue(deliveryDate(config.hoy, config.diasEntregaPorDefecto));
        if (!seriesLoaded && this.serie()) {
          this.form.controls.serie.setValue(this.serie()!.slice(0, 60));
          seriesLoaded = true;
        }
      });
    });
    effect(() => {
      if (!this.customerLookup.hasValue()) return;
      const entry = this.customerLookup.value()[0];
      if (entry && untracked(() => this.customer()?.id !== entry.id && (!this.dirty() || !!this.raw().clienteId))) {
        untracked(() => this.chooseCustomer(entry, false));
      }
    });
    effect(() => {
      const key = this.storageKey();
      if (!this.browser || !key) return;
      this.draftSavedAt.set(null);
      try {
        type Draft = ReturnType<typeof this.form.getRawValue>;
        const stored = JSON.parse(localStorage.getItem(key) ?? 'null') as Draft | { value: Draft; savedAt: number } | null;
        if (stored && 'value' in stored) {
          this.draft.set(stored.value);
          this.draftSavedAt.set(Number.isFinite(stored.savedAt) ? stored.savedAt : null);
        } else {
          this.draft.set(stored);
        }
      } catch { this.draft.set(null); }
    });
    effect((cleanup) => {
      const current = this.raw();
      const type = this.selectedType();
      const key = this.storageKey();
      if (!this.browser || !key || !this.dirty() || this.outcome()) return;
      const safe = { ...current, campos: publicFields(type, current.campos) };
      this.draftTimer = setTimeout(() => this.writeDraft(key, safe), 650);
      cleanup(() => clearTimeout(this.draftTimer));
    });
    effect(() => {
      const current = this.raw();
      if (current.cancelado && current.abono !== current.valorEstimado)
        untracked(() => this.form.controls.abono.setValue(current.valorEstimado));
    });
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.releasePhotos();
    });
  }

  protected typeIcon(icon: string) { return TYPE_ICONS[icon as keyof typeof TYPE_ICONS] ?? TYPE_ICONS.box; }

  protected async changeType(type: IntakeType, event: Event): Promise<void> {
    if (type.id === this.form.controls.tipoEquipoId.value) return;
    const current = this.form.controls.campos.getRawValue();
    if (Object.values(current).some(value => value.trim())) {
      event.preventDefault();
      const result = await this.dialogs.confirm({
        title: '¿Cambiar el tipo de equipo?',
        message: 'Se borrarán los datos específicos del tipo actual, incluidas las claves que hayas ingresado.',
        tone: 'warning',
        confirmText: 'Cambiar tipo de equipo',
        cancelText: 'Conservar tipo actual',
      });
      if (result !== 'confirm') return;
    }
    this.setType(type);
    this.dirty.set(true);
  }

  private setType(type: IntakeType, values?: Record<string, string>): void {
    this.form.setControl('campos', dynamicControls(type, values));
    this.form.controls.tipoEquipoId.setValue(type.id);
    this.reveal.set([]);
  }

  protected toggleSecret(key: string): void {
    this.reveal.update(keys => keys.includes(key) ? keys.filter(item => item !== key) : [...keys, key]);
  }

  protected inputCustomer(value: string): void {
    this.customerText.set(value);
    this.customer.set(null);
    this.form.controls.clienteId.setValue('');
    this.showCustomers.set(true);
    this.selectedOption.set(0);
    this.dirty.set(true);
  }

  protected clientKey(event: KeyboardEvent): void {
    if (event.key === 'Escape') {
      this.showCustomers.set(false);
      return;
    }
    const matches = this.matches();
    if (!this.showCustomers() || !matches.length) return;
    if (event.key === 'Enter') {
      event.preventDefault();
      this.chooseCustomer(matches[this.selectedOption()] ?? matches[0]);
    } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      const direction = event.key === 'ArrowDown' ? 1 : -1;
      this.selectedOption.update(index => (index + direction + matches.length) % matches.length);
    }
  }

  protected chooseCustomer(entry: IntakeCustomer, dirty = true): void {
    this.customer.set(entry);
    this.customerText.set(entry.nombre);
    this.form.controls.clienteId.setValue(entry.id);
    this.showCustomers.set(false);
    this.whatsApp.set(!!entry.telefono);
    if (dirty) this.dirty.set(true);
  }

  protected async addCustomer(): Promise<void> {
    this.quick.markAllAsTouched();
    if (this.quick.invalid || this.quickBusy()) return;
    this.quickBusy.set(true);
    this.quickError.set('');
    try {
      this.chooseCustomer(await firstValueFrom(this.api.newClient(this.quick.getRawValue())));
      this.quickOpen.set(false);
      this.quick.reset();
    } catch (error) { this.quickError.set(this.message(error, 'No se pudo registrar el cliente.')); }
    finally { this.quickBusy.set(false); }
  }

  protected checkHistory(): void { this.immediateHistory.set(this.raw().serie.trim()); }

  protected chip(name: 'accesorios' | 'danosVisibles', value: string, checked: boolean): void {
    const field = this.form.controls[name];
    const values = field.getRawValue();
    field.setValue(checked ? [...new Set([...values, value])] : values.filter(item => item !== value));
    this.dirty.set(true);
  }

  protected addChip(field: 'accesorios' | 'danosVisibles', input: HTMLInputElement): void {
    if (input.value.trim()) this.chip(field, input.value.trim(), true);
    input.value = '';
    input.focus();
  }

  protected suggested(field: 'accesorios' | 'danosVisibles'): string[] {
    const type = this.selectedType();
    return [...new Set([...(field === 'accesorios' ? type?.accesorios ?? [] : type?.danos ?? []), ...this.raw()[field]])];
  }

  protected useProblem(text: string): void {
    const control = this.form.controls.fallaReportada;
    if (!control.value.includes(text)) control.setValue([control.value.trim(), text].filter(Boolean).join('. '));
    this.dirty.set(true);
  }

  protected changePayment(): void {
    if (this.form.controls.formaPago.value) return;
    this.form.controls.cancelado.setValue(false);
    this.form.controls.abono.setValue('');
  }

  protected nextPhotoName(): string { return PHOTO_LABELS[this.photos().length] ?? 'Otra'; }

  protected async addPhotos(input: HTMLInputElement): Promise<void> {
    const files = [...(input.files ?? [])];
    input.value = '';
    if (this.processingPhotos() || !files.length) return;
    this.photoError.set('');
    this.processingPhotos.set(true);
    try {
      for (const file of files) {
        if (this.photos().length >= MAX_PHOTOS) { this.photoError.set('La orden admite hasta ocho fotos.'); break; }
        try {
          const prepared = await preparePhoto(file);
          if (this.destroyed) return;
          const label = (PHOTO_LABELS[this.photos().length] ?? 'Otra') as PhotoLabel;
          const preview = /\bhei[cf]\b/i.test(prepared.type) || /\.(heic|heif)$/i.test(file.name) ? null : URL.createObjectURL(prepared);
          this.photos.update(items => [...items, { id: this.uuid(), file: prepared,
            name: prepared.type === 'image/jpeg' ? 'equipo.jpg' : file.name, preview, label }]);
          this.dirty.set(true);
        } catch (error) { this.photoError.set(error instanceof Error ? error.message : 'No pudimos abrir una de las fotos.'); }
      }
    } finally { this.processingPhotos.set(false); }
  }

  protected removePhoto(id: string): void {
    const photo = this.photos().find(item => item.id === id);
    if (photo?.preview) URL.revokeObjectURL(photo.preview);
    this.photos.update(items => items.filter(item => item.id !== id));
    this.dirty.set(true);
  }

  protected labelPhoto(id: string, label: string): void {
    this.photos.update(items => items.map(photo => photo.id === id ? { ...photo, label: label as PhotoLabel } : photo));
  }

  protected movePhoto(event: CdkDragDrop<Photo[]>): void {
    if (event.previousIndex < this.photos().length && event.currentIndex < this.photos().length) {
      const items = [...this.photos()];
      moveItemInArray(items, event.previousIndex, event.currentIndex);
      this.photos.set(items);
    }
  }

  protected signatureStart(event: PointerEvent): void {
    const canvas = this.signatureCanvas()?.nativeElement;
    if (!canvas || this.pointer !== null || event.button !== 0) return;
    this.pointer = event.pointerId;
    canvas.setPointerCapture(event.pointerId);
    const context = canvas.getContext('2d');
    if (!context) return;
    const [x, y] = this.signaturePosition(canvas, event);
    context.beginPath();
    context.moveTo(x, y);
    context.lineTo(x + .2, y + .2);
    this.signatureMove(event);
  }

  protected signatureMove(event: PointerEvent): void {
    const canvas = this.signatureCanvas()?.nativeElement;
    if (!canvas || event.pointerId !== this.pointer) return;
    const context = canvas.getContext('2d');
    if (!context) return;
    const [x, y] = this.signaturePosition(canvas, event);
    context.lineWidth = 3;
    context.lineCap = 'round';
    context.strokeStyle = '#17202a';
    context.lineTo(x, y);
    context.stroke();
    context.beginPath();
    context.moveTo(x, y);
    this.signed.set(true);
  }

  protected signatureEnd(event: PointerEvent): void {
    if (event.pointerId === this.pointer) this.pointer = null;
  }

  protected clearSignature(): void {
    const canvas = this.signatureCanvas()?.nativeElement;
    if (canvas) canvas.getContext('2d')?.clearRect(0, 0, canvas.width, canvas.height);
    this.signature = null;
    this.signed.set(false);
    this.pointer = null;
  }

  protected confirmSignature(): void {
    if (!this.signed()) return;
    this.signatureCanvas()?.nativeElement.toBlob(blob => {
      if (!blob) return;
      this.signature = blob;
      this.signatureOpen.set(false);
      void this.submit();
    }, 'image/png');
  }

  private signaturePosition(canvas: HTMLCanvasElement, event: PointerEvent): [number, number] {
    const bounds = canvas.getBoundingClientRect();
    return [(event.clientX - bounds.left) * canvas.width / bounds.width,
      (event.clientY - bounds.top) * canvas.height / bounds.height];
  }

  protected errorFor(field: string): string {
    const error = this.serverErrors()[field]?.[0];
    if (error) return error;
    const control = this.form.get(field);
    if (!control || !control.invalid || (!control.touched && !this.submitted())) return '';
    if (control.hasError('issue')) return 'Describe la falla con al menos 10 caracteres.';
    if (control.hasError('required')) return 'Completa este campo.';
    if (control.hasError('maxlength')) return 'El texto supera la longitud permitida.';
    if (control.hasError('pattern')) return 'Ingresa un valor en USD con hasta dos decimales.';
    return 'Revisa el formato del campo.';
  }

  protected dismissError(field: string): void {
    if (!this.serverErrors()[field]) return;
    this.serverErrors.update(errors => Object.fromEntries(Object.entries(errors).filter(([key]) => key !== field)));
  }

  protected async submit(): Promise<void> {
    if (this.busy() || this.processingPhotos() || !this.config()) return;
    this.submitted.set(true);
    this.form.markAllAsTouched();
    const values = this.form.getRawValue();
    const estimate = decimalAmount(values.valorEstimado);
    const advance = values.cancelado ? estimate ?? 0 : decimalAmount(values.abono) ?? 0;
    const errors: Record<string, string[]> = {};
    if (values.fechaEntregaEstimada < this.config()!.hoy) errors['fechaEntregaEstimada'] = ['Elige una fecha desde hoy.'];
    if (advance > (estimate ?? 0)) errors['abono'] = ['El abono no puede superar el valor estimado.'];
    if (advance > 0 && !values.formaPago) errors['formaPago'] = ['Selecciona la forma de pago.'];
    if (values.cancelado && estimate === null) errors['valorEstimado'] = ['Ingresa el valor total cancelado.'];
    this.serverErrors.set(errors);
    if (this.form.invalid || Object.keys(errors).length) {
      this.error.set('Revisa los campos marcados antes de registrar.');
      this.focusFirst();
      return;
    }
    if (this.askSignature() && !this.signature) {
      this.signed.set(false);
      this.signatureOpen.set(true);
      return;
    }
    this.busy.set(true);
    this.error.set('');
    this.progress.set(0);
    const files = this.photos();
    const body = new FormData();
    body.set('datos', JSON.stringify({ ...values, solicitudId: this.submissionId, valorEstimado: estimate, abono: advance,
      formaPago: advance > 0 ? values.formaPago : null, etiquetasFotos: files.map(photo => photo.label) }));
    for (const photo of files) body.append('fotos', photo.file, photo.name);
    if (this.askSignature() && this.signature) body.set('firma', this.signature, 'firma.png');
    const printing = this.print() ? window.open('', '_blank') : null;
    try {
      const order = await this.api.create(body, percent => this.progress.set(percent));
      this.outcome.set({ order, customer: this.customer()?.nombre ?? '', equipment: this.equipmentLabel(),
        technician: this.selectedTech(), photos: files.length });
      this.eraseDraft();
      this.dirty.set(false);
      for (const control of Object.values(this.form.controls.campos.controls)) control.setValue('');
      this.signature = null;
      this.releasePhotos();
      if (this.print()) void this.openReceipt(order.id, printing);
      if (this.whatsApp() && this.customer()?.telefono) void this.openWhatsApp(order.id);
      afterNextRender(() => this.host.querySelector<HTMLElement>('.intake-success h1')?.focus(), { injector: this.injector });
    } catch (error) {
      printing?.close();
      this.error.set(this.message(error, 'No pudimos registrar el equipo. Puedes volver a intentarlo.'));
      if (error instanceof IntakeError) this.serverErrors.set(error.problem.errors ?? {});
      this.focusFirst();
    } finally {
      this.busy.set(false);
    }
  }

  protected equipmentLabel(): string {
    const { marca, modelo } = this.raw();
    return [marca.trim(), modelo.trim()].filter(Boolean).join(' ') || this.selectedType()?.nombre || '';
  }

  protected async openReceipt(id: string, reserved?: Window | null): Promise<void> {
    const popup = reserved === undefined ? window.open('', '_blank') : reserved;
    try {
      const file = await firstValueFrom(this.api.receipt(id, this.receiptFormat()));
      const url = URL.createObjectURL(file);
      if (popup) { popup.opener = null; popup.location.href = url; }
      else {
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = 'comprobante.pdf';
        anchor.click();
      }
      setTimeout(() => URL.revokeObjectURL(url), 60_000);
    } catch (error) {
      popup?.close();
      this.error.set(this.message(error, 'No se pudo abrir el comprobante.'));
    }
  }

  protected async openWhatsApp(id: string, userAction = false): Promise<void> {
    const popup = userAction ? window.open('', '_blank') : null;
    try {
      const response = await firstValueFrom(this.api.share(id));
      if (popup) { popup.opener = null; popup.location.href = response.url; }
      else if (!window.open(response.url, '_blank', 'noopener,noreferrer')) {
        this.shareLink.set(response.url);
      }
    } catch (error) {
      popup?.close();
      this.error.set(this.message(error, 'No se pudo abrir WhatsApp.'));
    }
  }

  protected readonly shareLink = signal('');

  protected reset(): void {
    const tech = this.raw().tecnicoId;
    const config = this.config();
    this.outcome.set(null);
    this.shareLink.set('');
    this.customer.set(null);
    this.customerText.set('');
    this.whatsApp.set(true);
    this.askSignature.set(false);
    this.signed.set(false);
    this.submitted.set(false);
    this.error.set('');
    this.serverErrors.set({});
    this.form.reset({ tecnicoId: tech, fechaEntregaEstimada: config ? deliveryDate(config.hoy, config.diasEntregaPorDefecto) : '' });
    if (config?.tipos[0]) this.setType(config.tipos[0]);
    this.submissionId = this.uuid();
    this.nextCode.reload();
  }

  protected recoverDraft(): void {
    const draft = this.draft();
    if (!draft) return;
    const type = this.config()?.tipos.find(item => item.id === draft.tipoEquipoId);
    if (type) this.setType(type, draft.campos);
    const { campos, tipoEquipoId, ...rest } = draft;
    void campos;
    void tipoEquipoId;
    this.form.patchValue(rest);
    this.dirty.set(true);
    this.draft.set(null);
  }

  protected cancel(): void { void this.router.navigateByUrl('/app/servicio/ordenes'); }
  hasUnsavedChanges(): boolean { return this.dirty(); }

  isRegistering(): boolean { return this.busy(); }

  async saveDraft(): Promise<void> {
    const key = this.storageKey();
    if (!this.browser || !key) throw new Error('No hay almacenamiento de borradores disponible.');
    const current = this.raw();
    const draft = { ...current, campos: publicFields(this.selectedType(), current.campos) };
    localStorage.setItem(key, JSON.stringify({ value: draft, savedAt: Date.now() }));
    clearTimeout(this.draftTimer);
  }

  protected async confirmDiscardDraft(): Promise<void> {
    const key = this.storageKey();
    const draft = this.draft();
    if (!key || !draft) return;
    const choice = await this.dialogs.confirm({
      title: '¿Descartar el borrador de recepción?',
      message: 'Se borrará el borrador guardado de este equipo. Si escribiste datos en el formulario actual, seguirán en pantalla.',
      tone: 'danger',
      confirmText: 'Descartar borrador',
      cancelText: 'Conservar borrador',
    });
    if (choice !== 'confirm' || this.storageKey() !== key || this.draft() !== draft) return;
    try {
      localStorage.removeItem(key);
      clearTimeout(this.draftTimer);
      this.draft.set(null);
      this.draftSavedAt.set(null);
    } catch {
      await this.dialogs.alert({
        title: 'No se pudo descartar el borrador',
        message: 'El navegador impidió borrar el borrador. Puedes intentar de nuevo.',
        tone: 'danger',
      });
    }
  }

  discardDraft(): void { this.eraseDraft(); }

  protected beforeUnload(event: BeforeUnloadEvent): void {
    if (!this.dirty() && !this.busy()) return;
    // Al recargar o cerrar, el navegador no espera un diálogo asíncrono ni muestra texto personalizado.
    event.preventDefault();
    event.returnValue = '';
  }

  private writeDraft(key: string, value: ReturnType<typeof this.form.getRawValue>): void {
    if (!this.browser || !key) return;
    try { localStorage.setItem(key, JSON.stringify({ value, savedAt: Date.now() })); } catch { /* El formulario conserva los cambios en memoria. */ }
  }

  private eraseDraft(): void {
    clearTimeout(this.draftTimer);
    if (this.browser && this.storageKey()) {
      try { localStorage.removeItem(this.storageKey()); } catch { /* El navegador puede bloquear el almacenamiento. */ }
    }
    this.draft.set(null);
  }

  private releasePhotos(): void {
    for (const photo of this.photos()) if (photo.preview) URL.revokeObjectURL(photo.preview);
    this.photos.set([]);
  }

  private focusFirst(): void {
    afterNextRender(() => {
      const field = this.host.querySelector<HTMLElement>('[aria-invalid="true"]:not([aria-disabled="true"])');
      field?.focus();
      field?.scrollIntoView({ block: 'center' });
    }, { injector: this.injector });
  }

  private message(error: unknown, fallback: string): string {
    if (error instanceof IntakeError) return error.message;
    if (error instanceof HttpErrorResponse && typeof error.error?.detail === 'string') return error.error.detail;
    return fallback;
  }

  private uuid(): string {
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = (bytes[6] & 15) | 64;
    bytes[8] = (bytes[8] & 63) | 128;
    const hex = Array.from(bytes, value => value.toString(16).padStart(2, '0')).join('');
    return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
  }
}
