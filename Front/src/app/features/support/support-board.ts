import { DragDropModule, CdkDragDrop } from '@angular/cdk/drag-drop';
import { SupportAccess } from '../platform/support-access';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthStore } from '../../core/auth/auth-store';
import { Toaster } from '../../shared/toaster';
import { Component, inject, signal, computed, linkedSignal } from '@angular/core';
import { SupportLive } from './support-live';
import { timer } from 'rxjs';
import { toSignal } from '@angular/core/rxjs-interop';
import { HttpClient } from '@angular/common/http';
import { rxResource } from '@angular/core/rxjs-interop';
import { LucideDynamicIcon, LucideStar, LucideZap } from '@lucide/angular';
import { Board, BoardBlockTemplate, BoardState } from '../../shared/board';
import { ICONS } from '../../shared/icons';
import { SupportApi, TicketStatus } from './support-api';

interface Company {
  id: string;
  name: string;
  logoInitials: string;
  logoBackground: string;
  plan: string;
  limit: number | null;
  users: number;
  last: string | null;
  errors: number;
}
interface Row {
  id: string;
  companyId: string;
  code: string;
  asunto: string;
  tipo: string;
  modulo: string;
  estado: TicketStatus;
  prioridad: string;
  asignadoAId: string | null;
  creadoEn: string;
  resueltoEn: string | null;
  primeraRespuestaEn: string | null;
  calificacion: number | null;
  ultimoUsuarioEn: string;
  ultimoSoporteEn: string | null;
  unread: boolean;
}
interface Access {
  companyId: string;
  startedAt: string;
  endedAt: string | null;
  expiresAt: string;
  ticket: string | null;
}
interface Report {
  now: string;
  goal: number;
  companies: Company[];
  tickets: Row[];
  accesses: Access[];
}
const hour = 3600000,
  day = 24 * hour;
const at = (s: string | null) => (s ? Date.parse(s) : 0);
const start = (t: number) => Math.floor((t - 5 * hour) / day) * day + 5 * hour;
const mean = (values: number[]) =>
  values.length ? values.reduce((a, b) => a + b, 0) / values.length : null;
export const elapsed = (ms: number) =>
  ms >= hour
    ? Math.floor(ms / hour) + ' h ' + Math.floor((ms % hour) / 60000) + ' min'
    : Math.max(0, Math.floor(ms / 60000)) + ' min';
export const openTicket = (r: Row) => !['Resuelto', 'Cerrado'].includes(r.estado);
export const waiting = (r: Row) => at(r.ultimoSoporteEn) >= at(r.ultimoUsuarioEn);

@Component({
  selector: 'nx-support-board',
  imports: [
    SupportAccess,
    FormsModule,
    RouterLink,
    DragDropModule,
    Board,
    BoardBlockTemplate,
    LucideDynamicIcon,
  ],
  styleUrls: [
    '../platform/audit/audit-base.css',
    '../platform/audit/audit-page.css',
    '../platform/audit/audit-blocks.css',
    './support-board.css',
  ],
  templateUrl: './support-board.html',
})
export class SupportBoard {
  readonly icons = ICONS;
  readonly board = new BoardState('soporte', {
    kpi: { title: 'Indicadores', width: 12, widths: [12], bare: true },
    board: { title: 'Tickets por estado', width: 12, widths: [12] },
    need: { title: 'Empresas que necesitan ayuda', width: 4, widths: [4, 6] },
    typ: { title: 'Por tipo', width: 4, widths: [4, 6] },
    acc: { title: 'Accesos de soporte · hoy', width: 4, widths: [4, 8, 12] },
  });
  readonly http = inject(HttpClient);
  readonly api = inject(SupportApi);
  readonly auth = inject(AuthStore);
  private toast = inject(Toaster);
  readonly options = rxResource({ stream: () => this.api.options() });
  readonly search = signal('');
  readonly filter = signal('Todos');
  readonly type = signal('');
  readonly all = signal(false);
  readonly changing = signal('');
  readonly states: TicketStatus[] = ['Abierto', 'EsperandoRespuesta', 'EnRevision', 'Resuelto'];
  readonly titles = [
    'Reportado',
    'Pendiente de solución',
    'En revisión por el desarrollador',
    'Resuelto',
  ];
  readonly filters = ['Todos', 'Míos', 'Sin asignar', 'Atrasados', 'Errores'];
  readonly visible = computed(() =>
    this.rows().filter((t) => {
      const q = this.search().trim().toLowerCase();
      if (
        q &&
        ![t.asunto, t.code, t.modulo, this.company(t.companyId)?.name]
          .join(' ')
          .toLowerCase()
          .includes(q)
      )
        return false;
      if (
        this.type() &&
        (this.type() !== t.tipo || at(t.creadoEn) < start(this.now()) - (this.range() - 1) * day)
      )
        return false;
      switch (this.filter()) {
        case 'Míos':
          return t.asignadoAId === this.auth.user()?.id;
        case 'Sin asignar':
          return !t.asignadoAId;
        case 'Atrasados':
          return this.late(t);
        case 'Errores':
          return t.tipo === 'Error';
        default:
          return true;
      }
    }),
  );
  readonly lanes = computed(() =>
    this.states.map((id, i) => ({
      id,
      title: this.titles[i],
      rows: this.visible().filter((t) =>
        i === 3
          ? !openTicket(t) && (this.all() || at(t.resueltoEn) >= start(this.now()))
          : t.estado === id,
      ),
    })),
  );
  agent(t: Row) {
    return this.options.value()?.agentes.find((a) => a.id === t.asignadoAId)?.nombre;
  }
  age(t: Row) {
    const ms = this.now() - at(t.creadoEn);
    return ms >= day ? Math.floor(ms / day) + ' d' : elapsed(ms);
  }
  left(t: Row) {
    return (this.data()?.goal ?? 8) * hour - (this.now() - at(t.ultimoUsuarioEn));
  }
  late(t: Row) {
    return openTicket(t) && !waiting(t) && this.left(t) < 0;
  }
  response(t: Row) {
    return !openTicket(t)
      ? 'Resuelto'
      : waiting(t)
        ? 'Esperando al cliente'
        : (this.late(t) ? 'Atrasado ' : 'Responder en ') + elapsed(Math.abs(this.left(t)));
  }
  move(e: CdkDragDrop<TicketStatus>) {
    const t: Row = e.item.data,
      estado = e.container.data;
    if (this.changing() || t.estado === estado || !e.isPointerOverContainer) return;
    this.changing.set(t.id);
    this.api.patch(t.id, { estado }).subscribe({
      next: () => {
        this.changing.set('');
        this.live.invalidate();
        this.toast.show('Estado actualizado');
      },
      error: () => {
        this.changing.set('');
        this.report.reload();
        this.toast.show('No se pudo cambiar el estado', 'err');
      },
    });
  }
  readonly entering = signal<Company | null>(null);
  readonly help = computed(() =>
    Array.from(this.companies().values())
      .map((c) => {
        const list = this.open().filter((t) => t.companyId === c.id);
        const late = list.filter((t) => this.late(t)).length,
          free = list.filter((t) => !t.asignadoAId).length;
        const alert = [
          late ? 'Atrasados ' + late : '',
          free ? 'Sin asignar ' + free : '',
          c.errors ? 'Errores ' + c.errors : '',
          c.limit != null && c.users >= c.limit ? 'Al límite' : '',
        ].filter(Boolean);
        return { c, alert: alert.join(' · '), ticket: list[0], score: alert.length };
      })
      .filter((x) => x.score)
      .sort((a, b) => b.score - a.score),
  );
  readonly types = computed(() =>
    ['Error', 'Consulta', 'Sugerencia'].map((name) => ({
      name,
      count: this.rows().filter(
        (t) => t.tipo === name && at(t.creadoEn) >= start(this.now()) - (this.range() - 1) * day,
      ).length,
    })),
  );
  readonly totalTypes = computed(() => this.types().reduce((n, t) => n + t.count, 0));
  byType(name: string) {
    this.type.set(name);
    this.search.set('');
    this.filter.set('Todos');
    this.all.set(true);
    document.getElementById('tickets')?.scrollIntoView({ block: 'nearest' });
  }
  readonly timeline = computed(() => {
    const today = start(this.now());
    const x = (ms: number) =>
      Math.max(0, Math.min(99, ((ms - today - 8 * hour) * 100) / (12 * hour)));
    return (this.data()?.accesses ?? [])
      .filter((g) => at(g.endedAt || g.expiresAt) > today)
      .map((g) => {
        const begin = at(g.startedAt),
          end = Math.min(this.now(), at(g.endedAt || g.expiresAt));
        return {
          name: this.company(g.companyId)?.name,
          ticket: g.ticket,
          left: x(begin),
          width: Math.max(1, x(end) - x(begin)),
          duration: elapsed(end - begin),
          time: new Date(begin).toLocaleTimeString('es-EC', {
            timeZone: 'America/Guayaquil',
            hour: '2-digit',
            minute: '2-digit',
            hour12: false,
          }),
        };
      });
  });
  readonly range = signal(7);
  readonly live = inject(SupportLive);
  readonly beat = toSignal(timer(60000, 60000), { initialValue: 0 });
  readonly report = rxResource({
    params: () => ({ revision: this.live.version(), beat: this.beat() }),
    stream: () => this.http.get<Report>('/api/admin/soporte/tablero'),
  });
  readonly data = linkedSignal<Report | undefined, Report | undefined>({
    source: () => (this.report.hasValue() ? this.report.value() : undefined),
    computation: (v, p) => v ?? p?.value,
  });
  readonly now = computed(() => at(this.data()?.now ?? null));
  readonly companies = computed(() => new Map(this.data()?.companies.map((c) => [c.id, c])));
  company(id: string) {
    return this.companies().get(id);
  }
  readonly rows = computed(() => this.data()?.tickets ?? []);
  readonly open = computed(() => this.rows().filter(openTicket));
  readonly kpis = computed(() => {
    const now = this.now(),
      today = start(now),
      from = today - (this.range() - 1) * day;
    const rows = this.rows(),
      open = this.open(),
      access = this.data()?.accesses ?? [];
    const stale = open.filter((r) => !waiting(r) && now - at(r.ultimoUsuarioEn) > day);
    const times = (a: number, b: number) =>
      mean(
        rows
          .filter((t) => at(t.primeraRespuestaEn) >= a && at(t.primeraRespuestaEn) < b)
          .map((t) => at(t.primeraRespuestaEn) - at(t.creadoEn)),
      );
    const scores = (a: number, b: number) =>
      rows
        .filter((t) => t.calificacion && at(t.resueltoEn) >= a && at(t.resueltoEn) < b)
        .map((t) => t.calificacion!);
    const grants = access.filter((g) => at(g.startedAt) >= from);
    const mins =
      grants.reduce(
        (n, g) => n + Math.min(now, at(g.endedAt || g.expiresAt)) - at(g.startedAt),
        0,
      ) / 60000;
    const series = (fn: (a: number, b: number) => number) =>
      Array.from({ length: 7 }, (_, i) =>
        fn(today + (i - 6) * day, Math.min(now + 1, today + (i - 5) * day)),
      );
    const activeAt = (t: Row, b: number) =>
      at(t.creadoEn) < b && (!t.resueltoEn || at(t.resueltoEn) >= b);
    const avg = times(from, now + 1),
      ratings = scores(from, now + 1);
    const count = (s: string) => open.filter((t) => t.estado === s).length;
    return [
      {
        tone: 'b',
        icon: ICONS.inbox,
        label: 'Abiertos',
        value: open.length,
        hint:
          'Reportados ' +
          count('Abierto') +
          ' · Pendientes ' +
          count('EsperandoRespuesta') +
          ' · En revisión ' +
          count('EnRevision'),
        series: series((_a, b) => rows.filter((t) => activeAt(t, b)).length),
      },
      {
        tone: 'r',
        icon: ICONS.clock,
        label: 'Sin respuesta +24 h',
        value: stale.length,
        hint:
          [...new Set(stale.map((t) => this.company(t.companyId)?.name))].join(' · ') || 'Al día',
        series: series(
          (_a, b) =>
            rows.filter(
              (t) =>
                activeAt(t, b) &&
                at(t.ultimoUsuarioEn) < b - day &&
                (!waiting(t) || at(t.ultimoSoporteEn) >= b),
            ).length,
        ),
      },
      {
        tone: 'g',
        icon: LucideZap.icon,
        label: 'Primera respuesta',
        value: avg === null ? '—' : elapsed(avg),
        hint:
          'Meta ' +
          this.data()?.goal +
          ' h · ' +
          (this.range() === 1 ? 'hoy' : this.range() + ' días'),
        series: series((a, b) => times(a, b) ?? 0),
      },
      {
        tone: 'v',
        icon: ICONS.shield,
        label: 'Accesos de soporte',
        value: grants.length,
        hint:
          Math.floor(mins) +
          ' min · En curso ' +
          access.filter((g) => !g.endedAt && at(g.expiresAt) > now).length,
        series: series(
          (a, b) => access.filter((g) => at(g.startedAt) >= a && at(g.startedAt) < b).length,
        ),
      },
      {
        tone: 'a',
        icon: LucideStar.icon,
        label: 'Satisfacción',
        value: ratings.length ? mean(ratings)!.toFixed(1).replace('.', ',') + ' / 5' : '—',
        hint: ratings.length + (ratings.length === 1 ? ' respuesta' : ' respuestas'),
        series: series((a, b) => mean(scores(a, b)) ?? 0),
      },
    ].map((k) => ({
      ...k,
      line: k.series
        .map(
          (n, i) => (i ? 'L' : 'M') + i * 33.33 + ',' + (31 - (26 * n) / Math.max(1, ...k.series)),
        )
        .join(' '),
    }));
  });
}
