import { CdkDrag, CdkDragHandle, CdkDropList, moveItemInArray, type CdkDragDrop } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, computed, effect, inject, linkedSignal, signal, viewChild } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import {
  LucideArrowLeft, LucideArrowRight, LucideCheck, LucideDynamicIcon, LucideFileSpreadsheet, LucideKeyRound, LucideListChecks, LucideLock, LucideLogOut, LucideMonitorSmartphone,
  LucideOctagonExclamationPoint, LucideRefreshCw, LucideServerCog, LucideShieldCheck, LucideShieldExclamationPoint, LucideShieldUser, LucideTerminal, LucideGlobeLock, LucideGlobe,
  LucideEyeOff, LucideGripVertical, LucideLayoutPanelTop, LucideMove, LucidePlus, LucideRotateCcw,
} from '@lucide/angular';
import { Subject, catchError, concatMap, EMPTY, firstValueFrom, of } from 'rxjs';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { Toaster } from '../../../shared/toaster';
import { AUDIT_CATEGORIES, AuditApi, dateOf, daysAgo, initials, plural, shortDay, timeOf, when, type AuditSummary, type DashboardLayout, type SupportSession } from './audit-data';
import { AuditHistory } from './audit-history';

const EMPTY_LAYOUT: DashboardLayout = { order: [], hidden: [], widths: {} };

/** Tablero de auditoría del superadministrador. */
@Component({
  selector: 'nx-audit-page',
  imports: [CdkDropList, CdkDrag, CdkDragHandle, LucideDynamicIcon, RouterLink, AuditHistory],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./audit-base.css', './audit-page.css', './audit-blocks.css', './audit-edit.css'],
  templateUrl: './audit-page.html',
})
export class AuditPage {
  private readonly api = inject(AuditApi);
  private readonly toaster = inject(Toaster);
  private readonly confirm = inject(ConfirmDialogService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly history = viewChild(AuditHistory);

  protected readonly icons = {
    shield: LucideShieldCheck.icon, broken: LucideShieldExclamationPoint.icon, lock: LucideLock.icon, export: LucideFileSpreadsheet.icon, support: LucideShieldUser.icon,
    logout: LucideLogOut.icon, list: LucideListChecks.icon, alert: LucideOctagonExclamationPoint.icon, key: LucideKeyRound.icon, check: LucideCheck.icon,
    refresh: LucideRefreshCw.icon, system: LucideServerCog.icon, script: LucideTerminal.icon, blocked: LucideGlobeLock.icon, globe: LucideGlobe.icon, device: LucideMonitorSmartphone.icon,
    customize: LucideLayoutPanelTop.icon, move: LucideMove.icon, grip: LucideGripVertical.icon, hide: LucideEyeOff.icon, add: LucidePlus.icon, restore: LucideRotateCcw.icon,
    before: LucideArrowLeft.icon, after: LucideArrowRight.icon,
  };
  protected readonly ranges = [{ days: 1, label: 'Hoy' }, { days: 7, label: '7 días' }, { days: 30, label: '30 días' }, { days: 90, label: '90 días' }];
  protected readonly range = signal(7);
  protected readonly category = signal('todas');
  protected readonly version = signal(0);
  protected readonly busy = signal('');
  protected readonly tip = signal<number | null>(null);

  protected readonly summary = rxResource({ params: () => ({ days: this.range(), version: this.version() }), stream: ({ params }) => this.api.summary(params.days) });
  protected readonly data = linkedSignal<AuditSummary | undefined, AuditSummary | undefined>({
    source: () => (this.summary.hasValue() ? this.summary.value() : undefined), computation: (value, previous) => value ?? previous?.value,
  });

  /** Bloques del tablero con su ancho original y los que admiten, en columnas de 12. */
  protected readonly blocks: Record<string, { title: string; width: number; widths: number[] }> = {
    kpi: { title: 'Indicadores', width: 12, widths: [12] }, integ: { title: 'Integridad del registro', width: 4, widths: [4, 6] },
    days: { title: 'Actividad por día', width: 8, widths: [6, 8, 12] }, cats: { title: 'Por tipo de acción', width: 4, widths: [4, 6] },
    who: { title: 'Quién hizo cambios', width: 4, widths: [4, 6] }, sec: { title: 'Seguridad', width: 4, widths: [4, 6] },
    sup: { title: 'Sesiones de soporte · hoy', width: 12, widths: [8, 12] }, log: { title: 'Historial completo', width: 12, widths: [12] },
  };
  protected readonly sizes: Record<number, string> = { 4: 'S', 6: 'M', 8: 'L', 12: 'XL' };
  protected readonly editing = signal(false);
  private readonly saved = rxResource({ stream: () => this.api.layout().pipe(catchError(() => of(EMPTY_LAYOUT))) });
  protected readonly layout = linkedSignal<DashboardLayout>(() => (this.saved.hasValue() ? this.saved.value() : EMPTY_LAYOUT));
  /** Orden completo: lo guardado primero y, detrás, los bloques que no existían cuando se guardó. */
  private readonly allBlocks = computed(() => {
    const saved = this.layout().order.filter((id) => id in this.blocks);
    return [...saved, ...Object.keys(this.blocks).filter((id) => !saved.includes(id))];
  });
  protected readonly order = computed(() => this.allBlocks().filter((id) => !this.layout().hidden.includes(id)));
  protected readonly hidden = computed(() => this.allBlocks().filter((id) => this.layout().hidden.includes(id)));
  protected readonly ready = computed(() => !!this.data() && !this.saved.isLoading());
  private readonly saves = new Subject<DashboardLayout>();

  /** Hora del servidor: el contador de soporte no depende del reloj de quien mira. */
  private readonly clock = signal(Date.now());
  private readonly offset = computed(() => { const d = this.data(); return d ? Date.parse(d.now) - Date.now() : 0; });

  protected readonly rangeText = computed(() => (this.range() === 1 ? 'hoy' : `${this.range()} días`));
  protected readonly kpis = computed(() => {
    const d = this.data();
    if (!d) return [];
    const { security: s, integrity: i } = d;
    const top = s.addresses[0];
    return [
      { tone: 'b', icon: this.icons.list, label: 'Acciones registradas', value: d.actions.value.toLocaleString('es-EC'), hint: `de ${plural(d.people, 'persona', 'personas')} · ${this.rangeText()}`, series: d.actions.series, category: 'todas' },
      { tone: 'v', icon: this.icons.alert, label: 'Cambios sensibles', value: d.sensitive.value.toLocaleString('es-EC'), hint: 'roles, planes, soporte y suspensiones', series: d.sensitive.series, category: 'sensibles' },
      { tone: 'r', icon: this.icons.support, label: 'Accesos de soporte', value: String(d.support.value), hint: `${plural(d.openSessions.length, 'abierto', 'abiertos')} · ${d.supportMinutes} min en total`, series: d.support.series, category: 'soporte' },
      { tone: 't', icon: this.icons.key, label: 'Intentos fallidos', value: d.failed.value.toLocaleString('es-EC'), hint: !top ? 'ninguno en este rango' : `${top.attempts} desde la misma IP${top.blocked ? ' · bloqueada' : ''}`, series: d.failed.series, category: 'seguridad' },
      { tone: i.intact === false ? 'r' : 'g', icon: i.intact === false ? this.icons.broken : this.icons.shield, label: 'Integridad', value: i.intact === null ? '—' : i.intact ? '100 %' : 'Alterado', hint: i.intact === null ? 'sin verificar todavía' : `${plural(i.total, 'registro', 'registros')} en la cadena`, series: i.intact === null ? i.series.map(() => 0) : i.series, category: 'sistema' },
    ].map((k) => ({ ...k, spark: this.spark(k.series, k.category === 'sistema') }));
  });
  protected readonly chart = computed(() => {
    const d = this.data();
    if (!d) return null;
    const max = Math.max(1, ...d.activity.map((a) => a.normal + a.sensitive));
    const raw = max / 3;
    const unit = 10 ** Math.floor(Math.log10(raw));
    const step = Math.max(1, [1, 2, 2.5, 5, 10].map((m) => m * unit).find((s) => s >= raw && Number.isInteger(s)) ?? Math.ceil(raw));
    const top = step * 3;
    const every = Math.ceil(d.activity.length / 8);
    const last = d.activity.length - 1;
    return {
      ticks: [3, 2, 1, 0].map((n) => n * step),
      bars: d.activity.map((a, i) => {
        const total = a.normal + a.sensitive;
        const label = d.days === 1 ? timeOf(a.from) : d.days === 7 ? shortDay(a.from) : dateOf(a.from).replace(/ (de )?\d{4}$/, '');
        return { ...a, total, label, shown: (last - i) % every === 0, height: (total / top) * 100, share: total ? (a.sensitive / total) * 100 : 0, left: ((i + 0.5) / d.activity.length) * 100 };
      }),
    };
  });
  protected readonly categories = computed(() => {
    const counts = this.data()?.categories ?? {};
    const max = Math.max(1, ...Object.values(counts));
    return AUDIT_CATEGORIES.map((c) => ({ ...c, count: counts[c.key] ?? 0, share: ((counts[c.key] ?? 0) / max) * 100 }));
  });
  protected readonly open = computed(() => (this.data()?.openSessions ?? []).map((s) => {
    const seconds = Math.max(0, Math.floor((this.clock() + this.offset() - Date.parse(s.startedAt)) / 1000));
    const [h, m, sec] = [Math.floor(seconds / 3600), Math.floor(seconds / 60) % 60, seconds % 60].map((n) => String(n).padStart(2, '0'));
    return { ...s, elapsed: `${h === '00' ? '' : h + ':'}${m}:${sec}`, limit: Math.round((Date.parse(s.expiresAt) - Date.parse(s.startedAt)) / 60_000), over: this.clock() + this.offset() > Date.parse(s.expiresAt) };
  }).filter((s) => !s.over));
  protected readonly hours = [8, 10, 12, 14, 16, 18, 20];
  protected readonly sessions = computed(() => (this.data()?.sessions ?? []).map((s) => {
    const midnight = Date.parse(`${daysAgo(0)}T00:00:00-05:00`);
    const position = (at: string | null) => Math.min(100, Math.max(0, (((at ? Date.parse(at) : Date.parse(this.data()!.now)) - midnight) / 3_600_000 - 8) / 12 * 100));
    const left = Math.min(position(s.startedAt), 99.2);
    return { ...s, left, width: Math.max(0.8, position(s.endedAt) - left), span: `${timeOf(s.startedAt)} – ${s.endedAt ? timeOf(s.endedAt) : 'ahora'}` };
  }));

  protected readonly time = timeOf;
  protected readonly when = when;
  protected readonly date = dateOf;
  protected readonly initials = initials;

  constructor() {
    // En fila: si se mueven dos bloques seguidos, el último en guardarse es siempre el último movimiento.
    this.saves.pipe(concatMap((layout) => this.api.saveLayout(layout).pipe(catchError(() => {
      this.toaster.show('No pudimos guardar tu diseño. Inténtalo de nuevo.', 'err');
      return EMPTY;
    }))), takeUntilDestroyed()).subscribe();
    const refresh = setInterval(() => { if (!document.hidden) this.summary.reload(); }, 60_000);
    inject(DestroyRef).onDestroy(() => clearInterval(refresh));
    effect((onCleanup) => {
      if (!this.data()?.openSessions.length) return;
      const tick = setInterval(() => this.clock.set(Date.now()), 1000);
      onCleanup(() => clearInterval(tick));
    });
  }

  protected width(id: string): number {
    const width = this.layout().widths[id];
    return this.blocks[id].widths.includes(width) ? width : this.blocks[id].width;
  }

  protected resize(id: string, width: number): void { this.change({ widths: { ...this.layout().widths, [id]: width } }); }
  protected hide(id: string): void { this.change({ hidden: [...this.layout().hidden, id] }); }
  protected add(id: string): void { this.change({ hidden: this.layout().hidden.filter((h) => h !== id) }); }
  protected drop(event: CdkDragDrop<unknown>): void { this.moveTo(event.previousIndex, event.currentIndex); }

  /** Mueve un bloque visible y conserva los ocultos al final. */
  protected moveTo(from: number, to: number): void {
    const order = [...this.order()];
    if (from === to || to < 0 || to >= order.length) return;
    moveItemInArray(order, from, to);
    this.change({ order: [...order, ...this.hidden()] });
  }

  private change(part: Partial<DashboardLayout>): void {
    this.layout.update((layout) => ({ ...layout, order: this.allBlocks(), ...part }));
    this.saves.next(this.layout());
  }

  protected async restore(): Promise<void> {
    await this.run('restore', async () => {
      await firstValueFrom(this.api.resetLayout());
      this.layout.set(EMPTY_LAYOUT);
      this.toaster.show('Diseño original restaurado');
    }, 'No pudimos restaurar el diseño.');
  }

  protected finish(): void {
    this.editing.set(false);
    this.toaster.show('Diseño guardado');
  }

  private spark(values: number[], full: boolean): { line: string; area: string } {
    const max = Math.max(1, ...values);
    const points = values.map((v, i) => `${((i / (values.length - 1)) * 200).toFixed(1)},${(full ? 31 - (v / 100) * 26 : 31 - (v / max) * 26).toFixed(1)}`).join(' L');
    return { line: `M${points}`, area: `M${points} L200,34 L0,34Z` };
  }

  protected show(category: string): void {
    this.category.set(category);
    this.host.nativeElement.querySelector('#historial')?.scrollIntoView({ behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', block: 'start' });
  }

  protected personIcon(name: string, userId: string | null) { return userId ? null : name === 'Sistema' ? this.icons.system : this.icons.script; }

  protected async export(): Promise<void> {
    await this.run('export', async () => {
      const response = await firstValueFrom(this.api.export(this.history()?.filters() ?? { desde: daysAgo(this.range() - 1) }));
      const url = URL.createObjectURL(response.body!);
      const link = Object.assign(document.createElement('a'), { href: url, download: /filename="?([^";]+)/.exec(response.headers.get('content-disposition') ?? '')?.[1] ?? 'auditoria.csv' });
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
      this.toaster.show('Exportación lista con los filtros actuales');
    }, 'No pudimos exportar la auditoría.');
  }

  protected async verify(): Promise<void> {
    await this.run('verify', async () => {
      const result = await firstValueFrom(this.api.verify());
      this.toaster.show(result.intact ? `Cadena verificada · ${plural(result.total, 'registro íntegro', 'registros íntegros')}` : result.problem ?? 'La cadena no coincide.', result.intact ? 'ok' : 'err');
      this.version.update((v) => v + 1);
    }, 'No pudimos verificar la cadena.');
  }

  protected async close(session: SupportSession): Promise<void> {
    if (await this.confirm.confirm({ title: `Cerrar el acceso a ${session.companyName}`, message: `${session.person} dejará de ver esta empresa de inmediato.`, confirmText: 'Cerrar sesión', tone: 'danger' }) !== 'confirm') return;
    await this.run('close', async () => {
      await firstValueFrom(this.api.closeSupport(session.id));
      this.toaster.show('Acceso de soporte cerrado y registrado.');
    }, 'No pudimos cerrar el acceso. Puede que ya haya terminado.');
    this.version.update((v) => v + 1);
  }

  private async run(name: string, action: () => Promise<void>, message: string): Promise<void> {
    this.busy.set(name);
    try { await action(); } catch { this.toaster.show(message, 'err'); } finally { this.busy.set(''); }
  }
}
