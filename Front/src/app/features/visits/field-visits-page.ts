import { WhatsAppConsent } from '../customers/whatsapp-consent';
import { Toaster } from '../../shared/toaster';
import { contactNumber } from '../../shared/contact-number';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { MaterialsUsed } from '../inventory/workshop/materials-used';
import { Dialog, type DialogRef } from '@angular/cdk/dialog';
import { Overlay } from '@angular/cdk/overlay';
import { HttpErrorResponse, HttpEventType } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, Injector, afterNextRender, computed, effect, inject, signal, viewChild, type TemplateRef } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { VisitMap, VisitPicker, type Point } from './visit-map';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon, LucideRouter } from '@lucide/angular';
import { filter, firstValueFrom, tap } from 'rxjs';
import { FieldVisitsApi, type FieldVisit, type FieldVisitType } from '../../api/visits/field-visits-api';
import { AuthStore } from '../../core/auth/auth-store';
import { SidebarData } from '../../layout/company/sidebar/sidebar-data';
import { ICONS } from '../../shared/icons';
import { decimalAmount, preparePhoto } from '../service/intake-form';
import { DateField } from '../../shared/date';

const TYPES = {
  Instalacion: { label: 'Instalación', tone: 'blue', icon: LucideRouter.icon },
  Mantenimiento: { label: 'Mantenimiento', tone: 'violet', icon: ICONS.wrench },
  RetiroEntrega: { label: 'Retiro / entrega', tone: 'teal', icon: ICONS.truck },
  RevisionCotizacion: { label: 'Revisión para cotizar', tone: 'amber', icon: ICONS.clipboard },
} satisfies Record<FieldVisitType, { label: string; tone: string; icon: typeof ICONS.wrench }>;
const STATES = {
  Pending: { label: 'Pendiente', tone: 'gray' }, Traveling: { label: 'En camino', tone: 'blue' },
  Started: { label: 'En sitio', tone: 'violet' }, Done: { label: 'Completada', tone: 'green' },
  Rescheduled: { label: 'Reprogramada', tone: 'amber' }, Cancelled: { label: 'Cancelada', tone: 'red' },
};

function today(): string { return new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Guayaquil' }).format(new Date()); }
function shift(value: string, days: number): string {
  const date = new Date(value + 'T12:00:00Z');
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

@Component({
  selector: 'nx-field-visits-page',
  imports: [DateField, WhatsAppConsent, CdkMenu, CdkMenuItem, CdkMenuTrigger, VisitMap, VisitPicker, CurrencyPipe, DatePipe, FormsModule, LucideDynamicIcon, RouterLink, MaterialsUsed],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './field-visits-page.html',
  styleUrls: ['./field-visits-page.css', './visit-wizard.css'],
})
export class FieldVisitsPage {
  private readonly toast = inject(Toaster);
  private readonly confirm = inject(ConfirmDialogService);
  protected readonly editing = signal<string | null>(null);
  protected async locate(v: FieldVisit, p: Point) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.position(v, p.latitud, p.longitud));
      this.editing.set(null);
      this.optimistic.set(null);
      this.day.reload();
    } catch (err) { this.error.set(this.message(err)); }
    finally { this.busy.set(false); }
  }
  protected readonly routeVisits = computed(() => this.visits().filter(visit =>
    visit.estado !== 'Cancelled' && (visit.direccion.trim() || (visit.latitud !== null && visit.longitud !== null))));
  protected readonly routeSegments = computed(() => {
    const stops = this.routeVisits().map(visit => this.mapTarget(visit));
    if (stops.length === 1) return [{ from: 1, to: 1, url: this.maps(this.routeVisits()[0]) }];
    const segments: { from: number; to: number; url: string }[] = [];
    for (let index = 0; index < stops.length - 1; index += 4) {
      const end = Math.min(index + 4, stops.length - 1);
      const params = new URLSearchParams({ api: '1', origin: stops[index], destination: stops[end], travelmode: 'driving' });
      if (end - index > 1) params.set('waypoints', stops.slice(index + 1, end).join('|'));
      segments.push({ from: index + 1, to: end + 1, url: 'https://www.google.com/maps/dir/?' + params });
    }
    return segments;
  });
  private readonly api = inject(FieldVisitsApi);
  private readonly sidebar = inject(SidebarData);
  private readonly auth = inject(AuthStore);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dialogs = inject(Dialog);
  private readonly overlay = inject(Overlay);
  private readonly injector = inject(Injector);
  private readonly changeSheet = viewChild<TemplateRef<unknown>>('changeSheet');
  private openedVisit = '';
  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly icons = ICONS;
  protected readonly types = TYPES;
  protected readonly states = STATES;
  protected readonly today = today();
  protected readonly selectedDay = computed(() => {
    const date = this.params().get('fecha') ?? '';
    return /^\d{4}-\d{2}-\d{2}$/.test(date) && Number.isFinite(Date.parse(date)) && shift(date, 0) === date ? date : this.today;
  });
  protected readonly weekStart = computed(() => shift(this.selectedDay(), -((new Date(this.selectedDay()).getUTCDay() + 6) % 7)));
  protected readonly canSchedule = computed(() => this.auth.can('Visits', 'Create'));
  protected readonly canOnSite = computed(() => this.auth.can('Service', 'Create'));
  protected readonly admin = computed(() => ['CompanyOwner', 'CompanyAdmin', 'GeneralManager'].includes(this.auth.workspace()?.role ?? ''));
  protected readonly team = computed(() => this.admin() && this.params().get('equipo') === 'true');
  private readonly tech = computed(() => this.team() ? undefined : this.auth.user()?.id);
  protected readonly day = rxResource({ params: () => ({ date: this.selectedDay(), tech: this.tech() }),
    stream: ({ params }) => this.api.list(params.date, params.tech) });
  protected readonly week = rxResource({ params: () => ({ date: this.weekStart(), tech: this.tech() }),
    stream: ({ params }) => this.api.week(params.date, params.tech) });
  protected readonly future = rxResource({ params: () => ({ date: this.selectedDay(), tech: this.tech() }),
    stream: ({ params }) => this.api.next(params.date, params.tech) });
  protected readonly options = rxResource({ stream: () => this.api.options() });
  private readonly optimistic = signal<FieldVisit | null>(null);
  protected readonly visits = computed(() => {
    const override = this.optimistic();
    return this.day.hasValue() ? this.day.value().map(v => v.id === override?.id ? override : v).filter(v => v.fecha === this.selectedDay()).sort((a,b) => a.hora.localeCompare(b.hora)) : [];
  });
  protected readonly completed = computed(() => this.visits().filter(v => v.estado === 'Done').length);
  protected readonly next = computed(() => this.visits().find(v => v.estado === 'Pending' || v.estado === 'Rescheduled'));
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly pendingConsent = signal<FieldVisit|null>(null);
  protected readonly departure = signal<string | null>(null);
  protected readonly notice = signal('');
  protected readonly whatsapp = signal<string | null>(null);
  protected readonly chosen = signal<FieldVisit | null>(null);
  protected readonly dialogError = signal('');
  protected readonly photos = signal<{ blob: Blob; url: string; name: string }[]>([]);
  protected readonly signed = signal(false);
  protected readonly progress = signal(0);
  protected readonly processing = signal(false);
  protected readonly visitTypes = Object.keys(TYPES) as FieldVisitType[];
  protected alerts = { reprogramar: false, finalizar: false, recordar: false };
  protected rules: { type: FieldVisitType; text: string; speed: boolean }[] = [];
  protected editRules(template: TemplateRef<unknown>) {
    if (!this.options.hasValue()) return;
    this.alerts = { ...this.options.value().avisos };
    const saved = this.options.value().tipos;
    this.rules = this.visitTypes.map(type => ({ type, text: saved[type].checks.join('\n'), speed: saved[type].speed }));
    this.dialogError.set('');
    this.modal = this.dialogs.open(template, { ariaLabel: 'Verificaciones por tipo de visita' });
  }
  protected async saveRules() {
    if (this.busy() || !this.options.hasValue()) return;
    const types = structuredClone(this.options.value().tipos);
    for (const row of this.rules) {
      types[row.type] = { checks: row.text.split('\n').map(s => s.trim()).filter(Boolean), speed: row.speed };
    }
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.configure(types, this.alerts));
      this.options.reload();
      this.modal?.close();
    } catch (err) { this.dialogError.set(this.message(err)); }
    finally { this.busy.set(false); }
  }
  protected readonly checklist = computed(() => {
    const v = this.chosen();
    return v && this.options.hasValue() ? this.options.value().tipos[v.tipo] : null;
  });
  protected readonly canDeliver = computed(() => this.auth.can('Service', 'Deliver'));
  protected delivery = { enabled: false, id: '', checked: {} as Record<string, boolean> };
  protected report = { work: '', speed: '', paid: '', payment: '', name: '', absent: false, absence: '', checks: Object.create(null) as Record<string, boolean> };
  protected reschedule = { date: '', time: '', reason: '', notify: true, cancel: false };
  private modal?: DialogRef;
  private pointer: number | null = null;

  constructor() {
    const resize = new ResizeObserver(() => centerDay(this.selectedDay()));
    function centerDay(fecha: string): void {
      const tab = document.getElementById('visits-day-' + fecha);
      const strip = tab?.parentElement;
      if (tab && strip) strip.scrollLeft += tab.getBoundingClientRect().left - strip.getBoundingClientRect().left
        - (strip.clientWidth - tab.clientWidth) / 2;
    }
    inject(DestroyRef).onDestroy(() => resize.disconnect());
    effect(() => {
      const fecha = this.selectedDay();
      if (this.params().get('fecha') !== fecha) {
        void this.router.navigate([], { relativeTo: this.route, queryParams: { fecha }, queryParamsHandling: 'merge', replaceUrl: true });
      }
      if (!this.week.hasValue()) return;
      afterNextRender(() => {
        const strip = document.getElementById('visits-day-' + fecha)?.parentElement;
        if (strip) resize.observe(strip);
        centerDay(fecha);
      }, { injector: this.injector });
    });
    inject(DestroyRef).onDestroy(() => { this.clearPhotos(); this.modal?.close(); });
    effect(() => {
      const id = this.params().get('visita');
      const action = this.params().get('accion');
      const template = this.changeSheet();
      const visit = this.visits().find(item => item.id === id);
      const key = id ? id + ':' + (action ?? '') : '';
      if (!visit || key === this.openedVisit) return;
      this.openedVisit = key;
      this.remember(visit);
      afterNextRender(() => {
        document.getElementById('visit-' + visit.id)?.scrollIntoView({ block: 'nearest' });
        if (action === 'reprogramar' && template && visit.estado !== 'Done' && visit.estado !== 'Cancelled') {
          this.openChange(visit, template);
        }
      }, { injector: this.injector });
    });
  }

  protected duration(minutes: number): string {
    const hours = Math.floor(minutes / 60);
    const rest = minutes % 60;
    return [hours && hours + ' h', rest && rest + ' min'].filter(Boolean).join(' ');
  }

  protected navigateDays(event: KeyboardEvent) {
    const tabs = Array.from((event.currentTarget as HTMLElement).querySelectorAll<HTMLButtonElement>('[role=tab]'));
    const index = tabs.indexOf(event.target as HTMLButtonElement);
    if (index < 0) return;
    const keys: Record<string, number> = { ArrowRight: index + 1, ArrowLeft: index - 1, Home: 0, End: tabs.length - 1 };
    if (!Object.hasOwn(keys, event.key)) return;
    event.preventDefault();
    const tab = tabs[(keys[event.key] + tabs.length) % tabs.length];
    tab.focus();
    tab.click();
  }

  protected choose(date: string): void { this.navigate({ fecha: date, visita: null, accion: null }); }
  protected goWeek(days: number): void { this.choose(shift(this.selectedDay(), days)); }
  protected scope(team: boolean): void { this.navigate({ equipo: team ? 'true' : null }); }
  private navigate(queryParams: Record<string, string | null>): void {
    this.optimistic.set(null);
    void this.router.navigate([], { relativeTo: this.route, queryParams, queryParamsHandling: 'merge' });
  }

  protected maps(v: FieldVisit): string {
    return 'https://www.google.com/maps/search/?api=1&query=' + encodeURIComponent(this.mapTarget(v));
  }
  private mapTarget(visit: FieldVisit): string {
    return visit.latitud !== null && visit.longitud !== null ? `${visit.latitud},${visit.longitud}` : `${visit.direccion}, Ecuador`;
  }
  protected readonly contactNumber = contactNumber;

  protected async move(v: FieldVisit, action: 'salir' | 'llegar' | 'reprogramar' | 'cancelar'): Promise<void> {
    if (this.busy()) return;
    if (action === 'cancelar' || action === 'reprogramar') {
      if (!this.reschedule.reason.trim()) { this.dialogError.set('Escribe el motivo.'); return; }
      if (action === 'cancelar' && await this.confirm.confirm({
        title: '¿Cancelar visita?', message: v.cliente + ' · ' + this.reschedule.reason.trim(),
        tone: 'danger', confirmText: 'Cancelar visita', cancelText: 'Volver'
      }) !== 'confirm') return;
    }
    this.remember(v);
    this.busy.set(true);
    this.error.set('');
    this.dialogError.set('');
    this.optimistic.set({ ...v, estado: ({ salir: 'Traveling', llegar: 'Started', cancelar: 'Cancelled', reprogramar: 'Rescheduled' } as const)[action],
      ...(action === 'reprogramar' ? { fecha: this.reschedule.date, hora: this.reschedule.time } : {}) });
    try {
      const data = this.reschedule;
      const changed = await firstValueFrom(this.api.move(v, action, action === 'reprogramar' || action === 'cancelar'
        ? { fecha: data.date, hora: data.time, motivo: data.reason, avisarCliente: data.notify } : {}));
      this.optimistic.set(changed.visita);
      this.departure.set(action === 'salir' ? v.id : null);
      this.done(action === 'salir' ? 'Salida registrada' : action === 'llegar' ? 'Llegada registrada' :
        action === 'cancelar' ? 'Visita cancelada' : 'Visita reprogramada', changed.whatsapp, changed.aviso);
    } catch (err) {
      this.optimistic.set(null);
      this.toast.show(this.message(err), 'err');
      (action === 'cancelar' || action === 'reprogramar' ? this.dialogError : this.error).set(this.message(err));
    } finally { this.busy.set(false); }
  }

  protected openChange(v: FieldVisit, template: TemplateRef<unknown>, cancel = false): void {
    this.reschedule = { date: v.fecha, time: v.hora.slice(0, 5), reason: '', notify: true, cancel };
    this.open(v, template, cancel ? 'Cancelar visita' : 'Reprogramar visita');
  }
  protected readonly step = signal(0);
  protected readonly steps = ['Trabajo realizado', 'Verificaciones y fotos', 'Materiales usados', 'Cobro y firma'];
  private baseline = '';
  private confirming = false;
  private draftState() { return JSON.stringify([this.report, this.delivery]); }
  protected previous() {
    this.dialogError.set('');
    this.step.update(i => Math.max(0, i - 1));
  }
  protected advance(materials: MaterialsUsed, canvas: HTMLCanvasElement) {
    const step = this.step();
    this.dialogError.set('');
    if (step === 0 && !this.report.work.trim()) return this.dialogError.set('Describe el trabajo realizado.');
    if (step === 1) {
      const rules = this.checklist();
      if (!rules) return this.dialogError.set('No se pudieron cargar las verificaciones.');
      if (rules.checks.some(text => !this.report.checks[text])) return this.dialogError.set('Completa las verificaciones de la visita.');
      if (rules.speed && !((decimalAmount(this.report.speed.trim()) ?? 0) > 0)) return this.dialogError.set('Indica la velocidad medida en Mbps.');
      if (this.processing()) return this.dialogError.set('Espera a que se procesen las fotos.');
    }
    if (step === 2 && materials.pending()) return this.dialogError.set('Confirma los materiales utilizados o deja la lista vacía antes de continuar.');
    if (step === 3) { void this.finish(canvas); return; }
    this.step.set(step + 1);
  }
  protected async discard() {
    if (this.busy() || this.processing() || this.confirming) return;
    const changed = this.baseline !== this.draftState() || this.photos().length || this.signed() || this.materials()?.dirty();
    this.confirming = true;
    try {
      if (!changed || await this.confirm.confirm({ title: '¿Cerrar sin guardar?', tone: 'warning',
        message: 'Perderás los cambios del informe. Los materiales ya confirmados se conservarán.', confirmText: 'Descartar cambios',
        cancelText: 'Seguir editando' }) === 'confirm') this.close();
    } finally { this.confirming = false; }
  }
  private readonly materials = viewChild(MaterialsUsed);
  protected openFinish(v: FieldVisit, template: TemplateRef<unknown>): void {
    this.clearPhotos();
    this.signed.set(false);
    this.progress.set(0);
    this.delivery = { enabled: false, id: '', checked: {} };
    this.report = { work: '', speed: '', paid: v.saldo > 0 ? v.saldo.toFixed(2) : '', payment: '', name: v.contacto ?? '',
      absent: false, absence: '', checks: Object.create(null) };
    this.step.set(0);
    this.baseline = this.draftState();
    this.open(v, template, 'Finalizar visita · ' + v.cliente, true);
    this.modal?.backdropClick.subscribe(() => void this.discard());
    this.modal?.keydownEvents.subscribe(e => { if (e.key === 'Escape') void this.discard(); });
  }
  protected readonly sharing = signal<{ id: string; url: string } | null>(null);
  protected async shareReport(v: FieldVisit) {
    this.remember(v);
    try {
      const { url } = await firstValueFrom(this.api.share(v.id));
      this.sharing.set({ id: v.id, url });
      try { await navigator.clipboard.writeText(url); } catch { /* El enlace también se puede copiar a mano. */ }
    } catch (err) { this.error.set(this.message(err)); }
  }

  protected async readReport(v: FieldVisit): Promise<void> {
    this.remember(v);
    try {
      const blob = await firstValueFrom(this.api.report(v.id));
      const link = document.createElement('a');
      const url = URL.createObjectURL(blob);
      link.href = url;
      link.download = v.codigo + '-informe.pdf';
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (err) { this.error.set(this.message(err)); }
  }
  protected remember(v: FieldVisit): void {
    this.sidebar.remember({ route: '/app/visitas?fecha=' + v.fecha + '&visita=' + v.id, label: v.codigo + ' · ' + v.cliente });
  }

  private open(v: FieldVisit, template: TemplateRef<unknown>, title: string, wizard = false): void {
    this.remember(v);
    this.chosen.set(v);
    this.dialogError.set('');
    this.modal = this.dialogs.open(template, { ariaLabel: title, restoreFocus: wizard ? true : '#visit-' + v.id + ' .visit-more', disableClose: wizard, maxWidth: wizard ? '100vw' : undefined,
      positionStrategy: window.matchMedia('(max-width: 767px)').matches ? this.overlay.position().global().centerHorizontally().bottom() : undefined });
  }
  protected close(): void { if (!this.busy()) { this.modal?.close(); this.clearPhotos(); } }

  protected async addPhotos(input: HTMLInputElement): Promise<void> {
    if (!input.files) return;
    const files = Array.from(input.files).slice(0, 8 - this.photos().length);
    input.value = '';
    this.processing.set(true);
    try {
      for (const file of files) {
        const blob = await preparePhoto(file);
        this.photos.update(photos => [...photos, { blob, name: file.name, url: URL.createObjectURL(blob) }]);
      }
    } catch { this.dialogError.set('Solo puedes adjuntar fotos válidas de hasta 10 MB.'); }
    finally { this.processing.set(false); }
  }
  protected removePhoto(index: number): void {
    const item = this.photos()[index];
    if (item) URL.revokeObjectURL(item.url);
    this.photos.update(photos => photos.filter((_, at) => at !== index));
  }
  private clearPhotos(): void {
    this.photos().forEach(photo => URL.revokeObjectURL(photo.url));
    this.photos.set([]);
  }

  protected signByName(canvas: HTMLCanvasElement) {
    const name = this.report.name.trim();
    if (!name) return;
    canvas.width = 720;
    canvas.height = 220;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    ctx.textAlign = 'center';
    ctx.font = '42px sans-serif';
    ctx.fillText(name, 360, 108, 680);
    ctx.font = '22px sans-serif';
    ctx.fillText('Conformidad por nombre escrito', 360, 158);
    this.signed.set(true);
  }

  protected sign(event: PointerEvent, canvas: HTMLCanvasElement, start = false): void {
    if (start) {
      this.pointer = event.pointerId;
      canvas.setPointerCapture(event.pointerId);
      if (!this.signed()) {
        const size = canvas.getBoundingClientRect();
        canvas.width = Math.max(1, Math.round(size.width * window.devicePixelRatio));
        canvas.height = Math.max(1, Math.round(size.height * window.devicePixelRatio));
      }
    }
    if (event.pointerId !== this.pointer) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    const box = canvas.getBoundingClientRect();
    const x = (event.clientX - box.left) * canvas.width / box.width;
    const y = (event.clientY - box.top) * canvas.height / box.height;
    ctx.lineWidth = 2 * window.devicePixelRatio;
    ctx.lineCap = 'round';
    if (start) { ctx.beginPath(); ctx.moveTo(x, y); }
    else { ctx.lineTo(x, y); ctx.stroke(); this.signed.set(true); }
  }
  protected endSignature(): void { this.pointer = null; }
  protected eraseSignature(canvas: HTMLCanvasElement): void {
    canvas.getContext('2d')?.clearRect(0, 0, canvas.width, canvas.height);
    this.signed.set(false);
  }

  protected async finish(canvas: HTMLCanvasElement): Promise<void> {
    const v = this.chosen();
    if (!v || this.busy() || this.processing()) return;
    const report = this.report;
    const paid = report.payment === 'pending' || !report.paid.trim() ? 0 : decimalAmount(report.paid);
    if (!report.work.trim() || paid === null || paid > v.saldo || paid > 0 && !report.payment ||
      (report.absent ? !report.absence.trim() : !report.name.trim() || !this.signed())) {
      this.dialogError.set('Completa el trabajo, revisa el cobro y registra la firma o el motivo de ausencia.');
      return;
    }
    this.busy.set(true);
    this.dialogError.set('');
    try {
      const form = new FormData();
      form.set('datos', JSON.stringify({ rowVersion: v.rowVersion, trabajo: report.work.trim(), velocidad: report.speed || null,
        verificaciones: Object.entries(report.checks).map(([text, ok]) => ({ text, ok })), cobrado: paid,
        formaPago: paid > 0 ? report.payment : null, firmadoPor: report.absent ? null : report.name,
        entregar: this.delivery.enabled, cedula: this.delivery.id,
        requisitos: Object.keys(this.delivery.checked).filter(key => this.delivery.checked[key]),
        motivoAusencia: report.absent ? report.absence : null }));
      for (const photo of this.photos()) form.append('fotos[]', photo.blob, photo.name);
      if (!report.absent) {
        const blob = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/png'));
        if (!blob) throw new Error('No pudimos leer la firma.');
        form.set('firma', blob, 'firma.png');
      }
      this.optimistic.set({ ...v, estado: 'Done', finalizoEn: new Date().toISOString() });
      const result = await firstValueFrom(this.api.finish(v.id, form).pipe(
        tap(event => { if (event.type === HttpEventType.UploadProgress && event.total)
          this.progress.set(Math.round(event.loaded / event.total * 100)); }),
        filter(event => event.type === HttpEventType.Response),
      ));
      this.optimistic.set(result.body?.visita ?? null);
      this.done('Visita finalizada', result.body?.whatsapp ?? null, result.body?.aviso);
      this.clearPhotos();
    } catch (err) {
      this.optimistic.set(null);
      this.toast.show(this.message(err), 'err');
      this.dialogError.set(this.message(err)); }
    finally { this.busy.set(false); }
  }

  private done(message: string, url: string | null, status?: string): void {
    this.notice.set(status ? message + ' · ' + status : message);
    if (message !== 'Salida registrada') this.departure.set(null);
    this.whatsapp.set(url);
    const visit = this.optimistic();
    this.pendingConsent.set(url && visit && !visit.acceptsWhatsApp && !visit.consentAnswered ? visit : null);
    this.modal?.close();
    if (this.day.hasValue()) this.day.set(this.visits());
    this.optimistic.set(null);
    this.toast.show(this.notice());
    this.api.refresh();
    this.day.reload();
    this.week.reload();
    this.future.reload();
  }
  private message(err: unknown): string {
    return err instanceof HttpErrorResponse ? err.error?.detail ?? 'No se pudo actualizar. Intenta nuevamente.' :
      'No se pudo actualizar. Intenta nuevamente.';
  }
}
