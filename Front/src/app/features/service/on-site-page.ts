import { CustomerVerification } from '../customers/customer-verification';
import { VisitPicker } from '../visits/visit-map';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, input, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormRecord, FormControl, NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon, LucideRouter } from '@lucide/angular';
import { firstValueFrom, map, switchMap, timer } from 'rxjs';
import { IntakeApi, type IntakeCustomer } from '../../api/service/intake-api';
import { OnSiteApi, type OnSiteStock, type SiteAddress, type OnSiteType, type OnSiteResult } from '../../api/service/on-site-api';
import { FieldVisitsApi } from '../../api/visits/field-visits-api';
import { AuthStore } from '../../core/auth/auth-store';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { decimalAmount, validEcuadorDocument } from './intake-form';

const STEPS = ['Cliente y lugar', 'Trabajo', 'Fecha', 'Confirmar'];
const WORK_ICONS = { router: LucideRouter.icon, wrench: ICONS.wrench, truck: ICONS.truck, clipboard: ICONS.clipboard };

@Component({
  selector: 'nx-on-site-page',
  imports: [CustomerVerification, VisitPicker, ReactiveFormsModule, RouterLink, LucideDynamicIcon, Modal, DatePipe, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './on-site-page.html',
  styleUrl: './on-site-page.css',
})
export class OnSitePage {
  private readonly intake = inject(IntakeApi);
  private readonly api = inject(OnSiteApi);
  private readonly visits = inject(FieldVisitsApi);
  private readonly dialogs = inject(ConfirmDialogService);
  protected readonly auth = inject(AuthStore);
  protected readonly canAssign = computed(() => ['CompanyOwner', 'CompanyAdmin', 'GeneralManager'].includes(this.auth.workspace()?.role ?? ''));
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  readonly clienteId = input<string>();
  readonly fecha = input<string>();
  protected readonly icons = ICONS;
  protected readonly steps = STEPS;
  protected readonly typeCatalog = rxResource({ stream: () => this.api.types() });
  protected readonly types = computed(() => this.typeCatalog.hasValue() ? this.typeCatalog.value().map(row => row.tipo) : []);
  protected readonly workType = signal<OnSiteType | null>(null);
  protected readonly extra = new FormRecord<FormControl<string>>({});
  protected workIcon(icon: string) { return WORK_ICONS[icon as keyof typeof WORK_ICONS] ?? ICONS.clipboard; }
  protected readonly step = signal(0);
  protected readonly maximum = signal(0);
  protected readonly busy = signal(false);
  protected readonly issues = signal<Record<string, string>>({});
  protected readonly failure = signal('');
  protected readonly search = signal('');
  protected readonly materialQuery = signal('');
  protected readonly materials = signal<{ item: OnSiteStock; amount: number }[]>([]);
  protected readonly materialCost = computed(() => this.materials().reduce((value, line) => value + line.amount * line.item.precio, 0));
  protected readonly searching = signal(false);
  protected readonly client = signal<IntakeCustomer | null>(null);
  protected readonly addresses = signal<SiteAddress[]>([]);
  protected readonly addressId = signal('');
  protected readonly manual = signal(false);
  protected readonly location = signal(false);
  protected readonly quick = signal(false);
  protected readonly quickError = signal('');
  protected readonly quickForm = this.fb.group({ nombre: '', identificacion: '', telefono: '' });
  protected readonly result = signal<OnSiteResult | null>(null);
  private request = 0;

  protected readonly form = this.fb.group({
    direccion: '', referencia: '', contacto: '', telefono: '', mapa: '', guardar: false, alias: '',
    tipoTrabajo: '', descripcion: '',
    tecnicoId: this.auth.user()?.id ?? '', fecha: '', duracionMinutos: 60, hora: '', valor: '', abono: '', whatsapp: false, recordatorio: false,
  });
  protected readonly data = toSignal(this.form.valueChanges.pipe(map(() => this.form.getRawValue())), { initialValue: this.form.getRawValue() });
  protected readonly catalog = rxResource({ stream: () => this.intake.catalog() });
  protected readonly results = rxResource({
    params: () => this.searching() && this.search().trim().length >= 2 ? this.search().trim() : undefined,
    stream: ({ params }) => timer(300).pipe(switchMap(() => this.intake.clients(params))),
  });
  private readonly slotTechnician = computed(() => this.data().tecnicoId);
  private readonly slotDate = computed(() => this.data().fecha);
  private readonly slotDuration = computed(() => this.data().duracionMinutos);
  protected readonly materialResults = rxResource({
    params: () => this.materialQuery().trim().length >= 2 ? { q: this.materialQuery().trim(), tech: this.slotTechnician() } : undefined,
    stream: ({ params }) => timer(250).pipe(switchMap(() => this.api.materials(params.q, params.tech))),
  });
  protected readonly slots = rxResource({
    params: () => {
      const tecnicoId = this.slotTechnician(), fecha = this.slotDate(), duracionMinutos = this.slotDuration();
      return tecnicoId && fecha && this.step() >= 2 ? { tecnicoId, fecha, duracionMin: duracionMinutos } : undefined;
    },
    stream: ({ params }) => this.api.availability(params),
  });
  protected readonly balance = computed(() => Math.max(0, (decimalAmount(this.data().valor) ?? 0) - (decimalAmount(this.data().abono) ?? 0)));
  protected readonly technician = computed(() => this.catalog.hasValue() ? this.catalog.value().tecnicos.find(t => t.id === this.data().tecnicoId)?.name ?? '' : '');
  protected readonly days = computed(() => {
    if (!this.catalog.hasValue()) return [];
    const today = this.catalog.value().hoy;
    return Array.from({ length: 4 }, (_, i) => new Date(Date.parse(today) + i * 86_400_000).toISOString().slice(0, 10));
  });

  constructor() {
    afterNextRender(() => {
      if (this.fecha()) this.form.controls.fecha.setValue(this.fecha()!);
      if (this.clienteId()) void firstValueFrom(this.intake.client(this.clienteId()!))
        .then(clients => { if (clients[0] && !this.client()) void this.chooseClient(clients[0]); }).catch(() => undefined);
    });
  }

  protected async chooseClient(client: IntakeCustomer): Promise<void> {
    const request = ++this.request;
    this.client.set(client);
    this.search.set(client.nombre);
    this.searching.set(false);
    this.addresses.set([]);
    this.addressId.set('');
    this.manual.set(false);
    this.form.patchValue({ direccion: '', contacto: '', telefono: client.telefono ?? '', whatsapp: !!client.telefono });
    this.form.controls.direccion.markAsPristine();
    try {
      const addresses = await firstValueFrom(this.api.addresses(client.id));
      if (request !== this.request) return;
      this.addresses.set(addresses);
      if (this.form.controls.direccion.dirty) { this.manual.set(true); this.addressId.set('otra'); return; }
      this.switchAddress(addresses.find(value => value.esPrincipal)?.id ?? addresses[0]?.id ?? 'otra');
    } catch { if (request === this.request) this.manual.set(true); }
  }

  protected customerText(value: string): void {
    ++this.request;
    this.search.set(value);
    this.client.set(null);
    this.searching.set(true);
  }
  protected initials(name: string): string { return name.trim().split(/\s+/).slice(0, 2).map(p => p[0]).join('').toUpperCase(); }
  protected switchAddress(id: string): void {
    const entry = this.addresses().find(value => value.id === id);
    this.addressId.set(id);
    this.manual.set(!entry);
    this.form.patchValue({ direccion: entry?.direccion ?? '', referencia: entry?.referencia ?? '',
      contacto: entry?.contactoNombre ?? '', telefono: entry?.contactoTelefono ?? this.client()?.telefono ?? '',
      whatsapp: !!(entry?.contactoTelefono ?? this.client()?.telefono), guardar: false, alias: '',
      mapa: entry?.latitud != null && entry.longitud != null ? entry.latitud + ',' + entry.longitud : '' });
    this.location.set(!!this.form.controls.mapa.value);
  }
  private coordinates(value: string): { latitud?: number; longitud?: number } {
    let source = value;
    try { source = decodeURIComponent(value); } catch { /* Acepta la coordenada tal como se pegó. */ }
    const match = source.match(/(?:@|[?&]q=|^\s*)(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)/);
    if (!match) return {};
    const latitud = Number(match[1]), longitud = Number(match[2]);
    return Math.abs(latitud) <= 90 && Math.abs(longitud) <= 180 ? { latitud, longitud } : {};
  }
  protected async createClient(): Promise<void> {
    const value = this.quickForm.getRawValue();
    if (!value.nombre.trim() || !validEcuadorDocument(value.identificacion)) {
      this.quickError.set('Escribe el nombre y una cédula o RUC ecuatoriano válido.'); return;
    }
    try {
      const created = await firstValueFrom(this.intake.newClient(value));
      this.quick.set(false);
      await this.chooseClient(created);
    } catch (error) { this.quickError.set(this.message(error)); }
  }
  protected chooseType(type: OnSiteType): void {
    if (this.data().tipoTrabajo === type.nombre) return;
    for (const key of Object.keys(this.extra.controls)) this.extra.removeControl(key);
    for (const field of type.campos) this.extra.addControl(field.clave, this.fb.control(''));
    this.workType.set(type);
    this.form.patchValue({ tipoTrabajo: type.nombre, duracionMinutos: type.duracionSugeridaMin, hora: '' });
    if (this.materials().length || !this.typeCatalog.hasValue()) return;
    const suggestions = this.typeCatalog.value().find(row => row.tipo.codigo === type.codigo)?.materiales ?? [];
    const technician = this.slotTechnician();
    void Promise.all(suggestions.slice(0, 25).map(async line => {
      const [item] = await firstValueFrom(this.api.materials(line.articuloId, technician));
      return item ? { item, amount: line.cantidad } : null;
    })).then(lines => {
      if (this.workType() === type && !this.materials().length)
        this.materials.set(lines.filter(line => line !== null));
    }).catch(() => undefined);
  }
  protected addMaterial(item: OnSiteStock): void {
    if (!this.materials().some(line => line.item.id === item.id)) this.materials.update(items => [...items, { item, amount: 1 }]);
    this.materialQuery.set('');
  }
  protected quantity(item: OnSiteStock, delta: number): void {
    this.materials.update(items => items.map(line => line.item.id === item.id ? { ...line, amount: Math.max(1, line.amount + delta) } : line));
  }
  protected removeMaterial(id: string): void { this.materials.update(items => items.filter(line => line.item.id !== id)); }
  protected chooseDay(day: string): void { this.form.patchValue({ fecha: day, hora: '' }); }
  protected resetTime(): void { this.form.controls.hora.setValue(''); }

  protected go(step: number): void {
    if (step > this.maximum() || step < 0) return;
    this.issues.set({});
    this.step.set(step);
    const suggested = this.materialCost() + (this.workType()?.manoDeObra ?? 0);
    if (step === 3 && !this.data().valor && suggested) this.form.controls.valor.setValue(suggested.toFixed(2));
    if (step === 2 && !this.data().fecha && this.days()[0]) this.chooseDay(this.days()[0]);
    this.focus();
  }
  protected next(): void {
    const v = this.data();
    const errors: Record<string, string> = {};
    switch (this.step()) {
      case 0:
        if (!this.client()) errors['cliente'] = 'Selecciona un cliente.';
        if (v.direccion.trim().length < 6) errors['direccion'] = 'Escribe una dirección de al menos 6 caracteres.';
        if (v.guardar && v.alias.trim().length < 2) errors['alias'] = 'Escribe un alias para guardar la dirección.';
        break;
      case 1:
        if (!v.tipoTrabajo) errors['tipo'] = 'Selecciona un tipo de trabajo.';
        if (v.descripcion.trim().length < 10) errors['descripcion'] = 'Describe el trabajo en al menos 10 caracteres.';
        break;
      case 2:
        if (!v.tecnicoId) errors['tecnico'] = 'Selecciona un técnico.';
        if (!this.slots.hasValue() || !this.slots.value().horasLibres.includes(v.hora)) errors['hora'] = 'Selecciona una hora libre.';
        break;
      case 3: void this.submit(); return;
    }
    if (Object.keys(errors).length) { this.issues.set(errors); this.focus(true); return; }
    this.maximum.update(max => Math.max(max, this.step() + 1));
    this.go(this.step() + 1);
  }
  canLeave(): boolean | Promise<boolean> {
    if (this.busy()) return false;
    if (this.result() || !this.client() && !this.form.dirty && !this.data().tipoTrabajo) return true;
    return this.dialogs.confirm({ title: '¿Salir sin agendar?', message: 'Se perderán los datos que ingresaste.',
      tone: 'warning', confirmTone: 'danger', confirmText: 'Salir sin guardar', cancelText: 'Seguir editando' }).then(choice => choice === 'confirm');
  }

  private async submit(): Promise<void> {
    if (this.busy() || !this.client()) return;
    const v = this.data();
    const estimate = v.valor ? decimalAmount(v.valor) : null;
    const advance = v.abono ? decimalAmount(v.abono) : 0;
    if (v.valor && estimate === null || advance === null || advance > (estimate ?? 0)) {
      this.issues.set({ pago: 'Escribe valores válidos. El abono no puede superar el estimado.' }); this.focus(true); return;
    }
    this.busy.set(true);
    this.failure.set('');
    try {
      const created = await firstValueFrom(this.api.create({ ...v, ...this.coordinates(v.mapa), guardarDireccion: v.guardar ? v.alias : undefined, clienteId: this.client()!.id, valorEstimado: estimate,
        datosTrabajo: this.extra.getRawValue(), materiales: this.materials().map(line => ({ articuloId: line.item.id, cantidad: line.amount })), abono: advance, confirmarWhatsapp: v.whatsapp, recordatorio: v.recordatorio }));
      this.result.set(created);
      this.visits.refresh();
      this.focus();
    } catch (error) {
      this.failure.set(this.message(error));
      if (error instanceof HttpErrorResponse && error.status === 409 && error.error?.code !== 'visit.stock') {
        this.resetTime();
        this.go(2);
        this.slots.reload();
      }
    } finally { this.busy.set(false); }
  }
  protected restart(): void {
    this.result.set(null); this.client.set(null); this.search.set(''); this.manual.set(false); this.form.reset();
    this.materials.set([]); this.workType.set(null); this.maximum.set(0); this.failure.set(''); this.go(0);
  }
  private message(error: unknown): string {
    return (error as HttpErrorResponse)?.error?.detail || 'No se pudo completar la operación. Intenta nuevamente.';
  }
  private focus(invalid = false): void {
    afterNextRender(() => {
      const root = this.host.nativeElement;
      const node = root.querySelector<HTMLElement>(invalid ? '[aria-invalid="true"]' : '[data-step-focus]');
      node?.scrollIntoView({ block: invalid ? 'center' : 'start' });
      node?.focus({ preventScroll: true });
    }, { injector: this.injector });
  }
}
