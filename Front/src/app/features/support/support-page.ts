import { A11yModule } from '@angular/cdk/a11y';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender,
  computed, effect, inject, input, linkedSignal, signal, untracked, viewChild } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom, of, switchMap, timer } from 'rxjs';
import { AuthStore } from '../../core/auth/auth-store';
import { FirstSteps } from '../home/first-steps';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { EmptyState } from '../../shared/ui';
import { STATUS_LABELS, STATUS_TONES, SupportApi, TICKET_STATUSES, type TicketAttachment,
  type TicketEntry, type TicketPatch, type TicketPriority, type TicketStatus } from './support-api';
import { SupportBoard } from './support-board';
import { ActiveSession } from './active-session';
import { SupportAccess } from '../platform/support-access';
import { SupportLive } from './support-live';
import { SupportFiles } from './support-files';
import { SupportUpload } from './support-upload';
import { reportedRoute, SUPPORT_MODULES, SupportReport } from './support-report';

const PRIORITIES: TicketPriority[] = ['Baja', 'Media', 'Alta'];
const RELATIVE = new Intl.RelativeTimeFormat('es', { numeric: 'auto' });
const REPLIES = [
  'Gracias por reportarlo. Estamos revisando lo que pasó.',
  '¿Puedes compartir una captura y los pasos para reproducir el problema?',
  'Aplicamos una corrección. ¿Puedes confirmar si ya funciona?',
];
const STATUS_NEXT: Record<TicketStatus, TicketStatus[]> = {
  Abierto: ['EsperandoRespuesta','EnRevision','Resuelto'], EnRevision: ['Abierto','EsperandoRespuesta', 'Resuelto'],
  EsperandoRespuesta: ['Abierto','EnRevision', 'Resuelto'], Resuelto: ['Abierto','EnRevision','EsperandoRespuesta','Cerrado'], Cerrado: [],
};
const localDay = (date: string) => new Date(date).toDateString();

@Component({
  selector: 'nx-support-page',
  imports: [A11yModule, SupportBoard, ActiveSession, SupportAccess, FirstSteps, RouterLink, FormsModule, DatePipe, LucideDynamicIcon, Modal, SupportReport, SupportUpload, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './support-page.html',
  styleUrls: ['./support-page.css','./ticket-drawer.css'],
})
export class SupportPage {
  private readonly api = inject(SupportApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly auth = inject(AuthStore);
  private readonly live = inject(SupportLive);
  private readonly injector = inject(Injector);
  private readonly threadElement = viewChild<ElementRef<HTMLElement>>('thread');
  protected readonly icons = ICONS;
  protected readonly labels = this.route.snapshot.data['admin'] ? {...STATUS_LABELS,Abierto:'Reportado',EsperandoRespuesta:'Pendiente de solución',EnRevision:'En revisión por el desarrollador'} : STATUS_LABELS;
  readonly boardView=viewChild(SupportBoard);
  readonly resolveAfter=signal(false);
  readonly editingReplies=signal(false);
  readonly draftReplies=signal('');
  get replyKey(){return 'nexo.support.replies.'+this.auth.user()?.id}
  editReplies(){this.draftReplies.set(this.quickReplies.join('\n'));this.editingReplies.set(true)}
  saveReplies(){
    this.quickReplies=this.draftReplies().split('\n').map(s=>s.trim()).filter(Boolean);
    localStorage.setItem(this.replyKey,this.quickReplies.join('\n'));
    this.editingReplies.set(false);
  }
  escapeDrawer(event:KeyboardEvent){
    if(this.admin&&this.id()&&!this.reportedAccess()&&!this.technicalOpen()&&!this.editingReplies()){
      event.preventDefault();void this.router.navigateByUrl(this.root);
    }
  }
  protected readonly tones = STATUS_TONES;
  protected readonly nextStatus = STATUS_NEXT;
  protected readonly statuses = TICKET_STATUSES;
  protected readonly priorities = PRIORITIES;
  protected quickReplies = localStorage.getItem(this.replyKey)?.split('\n').filter(Boolean)??REPLIES;
  protected readonly modules = SUPPORT_MODULES;
  protected readonly admin = this.route.snapshot.data['admin'] === true;
  protected readonly root = this.admin ? '/admin/soporte' : '/app/soporte';

  readonly id = input<string>();
  readonly nuevo = input<string>();
  readonly origen = input<string>();
  readonly ayuda = input<string>();
  readonly asunto = input<string>();
  readonly tipoReporte = input<string>();
  protected readonly initialType = computed(() => this.tipoReporte() === 'Consulta' ? 'Consulta' : 'Error');
  protected readonly viewportHeight = signal<number | null>(null);
  protected readonly reportOpen = linkedSignal(() => !this.admin && this.nuevo() === 'true');
  protected readonly helpOpen = linkedSignal(() => !this.admin && this.ayuda() === 'true');
  protected readonly company = signal(false);
  protected readonly query = signal('');
  protected readonly status = signal('');
  protected readonly indicator = signal('');
  protected readonly companyId = signal('');
  protected readonly type = signal('');
  protected readonly priority = signal('');
  protected readonly filterModule = signal('');
  protected readonly assignee = signal('');
  protected readonly overdue = signal(false);
  private readonly filters = computed(() => ({
    empresa: this.company(), q: this.query().trim(), estado: this.status(), indicador: this.indicator(),
    empresaId: this.companyId(), tipo: this.type(), prioridad: this.priority(), modulo: this.filterModule(),
    asignadoA: this.assignee(), sinRespuesta: this.overdue(),
  }));
  protected readonly page = linkedSignal({ source: this.filters, computation: () => 1 });
  private readonly refresh = signal(0);
  private readonly tick = toSignal(timer(0, 30_000), { initialValue: 0 });
  private readonly revision = computed(() => ({ event: this.live.version(), local: this.refresh(),
    poll: !this.live.connected() ? this.tick() : 0, identity: this.auth.workspace()?.id ?? 'admin' }));
  protected readonly summary = rxResource({
    params: () => ({ company: this.company(), revision: this.revision() }),
    stream: ({ params }) => this.api.summary(this.admin, params.company),
  });
  protected readonly tickets = rxResource({
    params: () => ({ filters: this.filters(), page: this.page(), revision: this.revision() }),
    stream: ({ params }) => timer(150).pipe(switchMap(() =>
      this.api.list(this.admin, { ...params.filters, pagina: params.page }),
    )),
  });
  protected readonly details = rxResource({
    params: () => this.id() ? { id: this.id()!, identity: this.auth.workspace()?.id } : undefined,
    stream: ({ params }) => this.api.detail(this.admin, params.id),
  });
  private readonly latest = rxResource({
    params: () => this.id() ? { id: this.id()!, identity: this.auth.workspace()?.id } : undefined,
    stream: ({ params }) => this.api.thread(this.admin, params.id),
  });
  protected readonly options = rxResource({ stream: () => this.admin ? this.api.options() : of(null) });
  private readonly older = linkedSignal({ source: this.id, computation: () => [] as TicketEntry[] });
  private readonly olderCursor = linkedSignal({ source: this.id, computation: () => undefined as string | undefined });
  protected readonly canLoadOlder = computed(() => this.olderCursor() ??
    (this.latest.hasValue() ? this.latest.value().antesDe : null));
  protected readonly entries = computed(() => {
    const latest = this.latest.hasValue() ? this.latest.value().entradas : [];
    return [...new Map([...this.older(), ...latest].map((entry) => [entry.id, entry])).values()]
      .sort((a, b) => a.creadoEn.localeCompare(b.creadoEn) || a.id.localeCompare(b.id));
  });

  protected readonly message = linkedSignal({ source: this.id, computation: () => '' });
  protected readonly note = linkedSignal({ source: this.id, computation: () => false });
  protected readonly files = new SupportFiles();
  protected readonly busy = signal(false);
  protected readonly loadingOlder = signal(false);
  protected readonly error = signal('');
  protected readonly reportedAccess = signal<{ route: string; company: string; ticket: string } | null>(null);
  protected readonly technicalOpen = linkedSignal({ source: this.id, computation: () => false });
  protected readonly ratingOpen = linkedSignal({ source: this.id, computation: () => false });
  protected readonly reopenOpen = linkedSignal({ source: this.id, computation: () => false });
  protected readonly typing = signal(false);
  protected readonly rating = signal(0);
  protected readonly comment = signal('');
  protected readonly reopenMessage = signal('');
  private lastTyping = 0;

  constructor() {
    const destroy = inject(DestroyRef);
    destroy.onDestroy(() => this.files.clear());
    afterNextRender(() => {
      const viewport = window.visualViewport;
      if (!viewport) return;
      const resize = () => this.viewportHeight.set(Math.round(viewport.height));
      resize();
      viewport.addEventListener('resize', resize);
      destroy.onDestroy(() => viewport.removeEventListener('resize', resize));
    });
    effect(() => {
      this.revision();
      untracked(() => {
        if (!this.id()) return;
        this.latest.reload();
        this.details.reload();
      });
    });
    effect(() => {
      this.id();
      untracked(() => { this.files.clear(); this.error.set(''); });
    });
    effect((cleanup) => {
      const id = this.id();
      if (!id || !this.live.connected()) return;
      this.live.room('Abrir', id);
      cleanup(() => this.live.room('Salir', id));
    });
    effect((cleanup) => {
      const typing = this.live.typing();
      const active = typing?.id === this.id() && Date.now() - (typing?.at ?? 0) < 4000;
      this.typing.set(active);
      if (active) {
        const timerId = setTimeout(() => this.typing.set(false), 4000);
        cleanup(() => clearTimeout(timerId));
      }
    });
    let seen = '';
    effect(() => {
      const id = this.id();
      if (!id || !this.latest.hasValue()) return;
      const last = this.latest.value().entradas.at(-1)?.id ?? '';
      const detailState = this.details.hasValue() ? this.details.value().ticket.actualizadoEn : '';
      const key = id + ':' + last + ':' + detailState;
      if (key === seen || !detailState) return;
      seen = key;
      this.api.read(this.admin, id).subscribe({ next: () => this.live.refreshBadge(), error: () => { seen = ''; } });
      this.renderThread((element) => { element.scrollTop = element.scrollHeight; });
    });
  }

  private renderThread(update: (element: HTMLElement) => void): void {
    afterNextRender(() => {
      const element = this.threadElement()?.nativeElement;
      if (element) update(element);
    }, { injector: this.injector });
  }

  protected closeReport(): void {
    this.reportOpen.set(false);
    if (this.nuevo()) void this.router.navigate([this.root], { replaceUrl: true });
  }

  protected created(id: string): void {
    this.reportOpen.set(false);
    this.live.invalidate();
    void this.router.navigate([this.root, id]);
  }

  protected closeHelp(): void {
    this.helpOpen.set(false);
    if (this.ayuda()) void this.router.navigate([this.root], { replaceUrl: true });
  }

  protected selectIndicator(indicator: string): void {
    this.status.set('');
    this.indicator.set(this.indicator() === indicator ? '' : indicator);
  }

  protected moduleLabel(module: string): string {
    return this.modules.find(([key]) => key === module)?.[1] ?? module;
  }

  protected relative(date: string): string {
    this.tick();
    const minutes = Math.trunc((Date.parse(date) - Date.now()) / 60_000);
    if (Math.abs(minutes) < 1) return 'Ahora';
    if (Math.abs(minutes) < 60) return RELATIVE.format(minutes, 'minute');
    if (Math.abs(minutes) < 1440) return RELATIVE.format(Math.trunc(minutes / 60), 'hour');
    return RELATIVE.format(Math.trunc(minutes / 1440), 'day');
  }

  protected newDay(entry: TicketEntry, prior: TicketEntry | undefined): boolean {
    return !prior || localDay(entry.creadoEn) !== localDay(prior.creadoEn);
  }

  protected eventText(entry: TicketEntry): string {
    if (entry.evento === 'EstadoCambiado') return 'El estado cambió a ' + (this.labels[entry.valorNuevo as TicketStatus] ?? entry.valorNuevo);
    if (entry.evento === 'PrioridadCambiada') return 'Soporte cambió la prioridad a ' + entry.valorNuevo;
    return entry.valorNuevo ? 'Soporte asignó el ticket a ' + entry.valorNuevo : 'Soporte quitó la asignación';
  }

  protected routeLink(route: string | undefined): string { return reportedRoute(route); }

  protected requestAccess(route: string, company: string, ticket: string): void {
    this.technicalOpen.set(false);
    this.reportedAccess.set({ route, company, ticket });
  }

  protected async olderMessages(): Promise<void> {
    const id = this.id();
    const cursor = this.canLoadOlder();
    if (!id || !cursor || this.loadingOlder()) return;
    this.loadingOlder.set(true);
    const element = this.threadElement()?.nativeElement;
    const oldHeight = element?.scrollHeight ?? 0;
    const oldScroll = element?.scrollTop ?? 0;
    try {
      const result = await firstValueFrom(this.api.thread(this.admin, id, cursor));
      if (this.id() !== id) return;
      this.older.update((older) => [...result.entradas, ...older]);
      this.olderCursor.set(result.antesDe ?? '');
      this.renderThread((thread) => { thread.scrollTop = oldScroll + thread.scrollHeight - oldHeight; });
    } catch (error) { this.reportError(error); }
    finally { this.loadingOlder.set(false); }
  }

  protected sendKey(event: KeyboardEvent): void {
    if (event.key !== 'Enter' || (this.admin && !event.ctrlKey && !event.metaKey) || event.shiftKey || event.isComposing) return;
    event.preventDefault();
    void this.send();
  }

  protected messageChanged(value: string): void {
    this.message.set(value);
    const id = this.id();
    const now = Date.now();
    if (id && !this.note() && now - this.lastTyping > 1500) {
      this.lastTyping = now;
      this.live.room('Escribiendo', id);
    }
  }

  protected drop(event: DragEvent): void { event.preventDefault(); this.files.add(event.dataTransfer?.files ?? null); }
  protected paste(event: ClipboardEvent): void { this.files.add(event.clipboardData?.files ?? null); }

  protected async send(): Promise<void> {
    const id = this.id();
    const text = this.message().trim();
    if (!id || (!text && !this.files.entries().length)) return;
    const body = new FormData();
    body.set('contenido', text);
    body.set('esNotaInterna', String(this.admin && this.note()));
    this.files.append(body);
    if (await this.act(() => firstValueFrom(this.api.send(this.admin, id, body))) && this.id() === id) {
      this.message.set('');
      this.files.clear();
      if(this.admin&&!this.note()&&this.resolveAfter()){this.resolveAfter.set(false);await this.patch({estado:'Resuelto'})}
    }
  }

  protected async patch(change: TicketPatch): Promise<void> {
    const id = this.id();
    if (id) await this.act(() => firstValueFrom(this.api.patch(id, change)));
  }

  protected async confirm(): Promise<void> {
    const id = this.id();
    if (id && await this.act(() => firstValueFrom(this.api.action(id, 'confirmar')))) this.ratingOpen.set(true);
  }

  protected async rate(): Promise<void> {
    const id = this.id();
    if (id && this.rating() && await this.act(() => firstValueFrom(this.api.action(id, 'calificar',
      { calificacion: this.rating(), comentario: this.comment() })))) this.ratingOpen.set(false);
  }

  protected async reopen(): Promise<void> {
    const id = this.id();
    if (id && this.reopenMessage().trim() && await this.act(() => firstValueFrom(this.api.action(id, 'reabrir',
      { contenido: this.reopenMessage().trim() })))) this.reopenOpen.set(false);
  }

  protected async download(file: TicketAttachment): Promise<void> {
    try {
      const blob = await firstValueFrom(this.api.attachment(file.url));
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = file.nombreArchivo;
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) { this.reportError(error); }
  }

  private async act(action: () => Promise<unknown>): Promise<boolean> {
    if (this.busy()) return false;
    this.busy.set(true);
    this.error.set('');
    try {
      await action();
      this.refresh.update((value) => value + 1);
      this.live.refreshBadge();
      this.boardView()?.report.reload();
      return true;
    } catch (error) {
      this.reportError(error);
      return false;
    } finally { this.busy.set(false); }
  }

  private reportError(error: unknown): void {
    const message = error instanceof HttpErrorResponse ? error.error?.detail : null;
    this.error.set(message || 'No pudimos completar la acción. Intenta de nuevo.');
  }
}

