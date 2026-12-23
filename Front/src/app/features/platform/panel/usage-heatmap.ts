import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import type { PanelHeatmap } from './panel-data';

const DAYS = ['lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado', 'domingo'];

/** Acciones por día y hora de Ecuador. Muestra de 7 a 21 h y se amplía si hubo actividad fuera de ese horario. */
@Component({
  selector: 'nx-usage-heatmap',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './chart-tip.css',
  styles: `
    :host{display:block;min-width:0;container-type:inline-size}
    .wrap{position:relative}
    .hm{display:grid;gap:3px;font-size:11px;color:#5d6680}
    .c{aspect-ratio:1.6;border-radius:3px;min-width:0}.c.on{outline:2px solid #141a2b;outline-offset:-1px}
    .l{display:flex;align-items:center}.x{text-align:center;overflow:visible;white-space:nowrap}
    .scale{display:flex;align-items:center;gap:6px;flex-wrap:wrap;font-size:11px;color:#5d6680;margin-top:10px}.scale i{width:18px;height:10px;border-radius:2px}.scale span{margin-left:auto}
    .k0{background:#f2f4f8}.k1{background:#cce3fd}.k2{background:#84b9f3}.k3{background:#338ced}.k4{background:#1b64be}.k5{background:#0e3d7e}
    @container (max-width:420px){.hm{gap:2px}.x.odd{visibility:hidden}.c{aspect-ratio:1}}
  `,
  template: `
    @let m = map();
    <div class="wrap" (pointerleave)="active.set(null)">
      <div class="hm" role="img" [attr.aria-label]="label()" [style.grid-template-columns]="'28px repeat(' + m.hours.length + ',minmax(0,1fr))'" (pointerover)="show($event)" (pointerdown)="show($event)">
        <span></span>@for (h of m.hours; track h; let odd = $odd) { <span class="x" [class.odd]="odd">{{ h }}</span> }
        @for (row of m.rows; track row.day; let r = $index) {
          <span class="l">{{ row.day.slice(0, 3) }}</span>
          @for (cell of row.cells; track cell.hour; let i = $index) { <span [class]="'c k' + cell.level" [class.on]="active()?.row === r && active()?.index === i" [attr.data-row]="r" [attr.data-index]="i"></span> }
        }
      </div>
      @if (active(); as a) {
        <div class="tip" [class.l]="a.x < 25" [class.r]="a.x > 75" [style.left.%]="a.x" [style.top.px]="a.y"><b>{{ a.count }}</b> {{ a.count === 1 ? 'acción' : 'acciones' }} <span>· {{ a.title }}</span></div>
      }
    </div>
    <div class="scale" aria-hidden="true">Menos @for (k of [0, 1, 2, 3, 4, 5]; track k) { <i [class]="'k' + k"></i> } Más<span>{{ peak() ? 'Pico: ' + peak() : 'Sin actividad todavía' }}</span></div>
  `,
})
export class UsageHeatmap {
  readonly data = input.required<PanelHeatmap>();
  protected readonly active = signal<{ row: number; index: number; x: number; y: number; count: number; title: string } | null>(null);

  protected readonly map = computed(() => {
    const cells = this.data().cells;
    const used = cells.flatMap((row) => row.flatMap((n, hour) => (n ? [hour] : [])));
    const [from, to] = [Math.min(7, ...used), Math.max(21, ...used)];
    const max = Math.max(1, ...cells.flat());
    const hours = Array.from({ length: to - from + 1 }, (_, i) => from + i);
    return { hours, rows: cells.map((row, d) => ({ day: DAYS[d], cells: hours.map((hour) => ({ hour, count: row[hour], level: Math.ceil((row[hour] / max) * 5) })) })) };
  });
  protected readonly peak = computed(() => {
    const all = this.map().rows.flatMap((row) => row.cells.map((c) => ({ ...c, day: row.day })));
    const top = all.reduce((best, c) => (c.count > best.count ? c : best));
    return top.count ? `${top.day} ${top.hour}:00` : '';
  });
  protected readonly label = computed(() => {
    const days = this.map().rows.map((row) => `${row.day}: ${row.cells.reduce((sum, c) => sum + c.count, 0)}`).join(', ');
    return `Acciones por día y hora de Ecuador. ${days}. ${this.peak() ? `Pico: ${this.peak()}.` : 'Sin actividad todavía.'}`;
  });

  protected show(event: Event): void {
    const cell = (event.target as HTMLElement).closest<HTMLElement>('[data-row]');
    if (!cell) return this.active.set(null);
    const [row, index] = [Number(cell.dataset['row']), Number(cell.dataset['index'])];
    const { day, cells } = this.map().rows[row];
    const wrap = cell.offsetParent as HTMLElement;
    this.active.set({ row, index, x: ((cell.offsetLeft + cell.offsetWidth / 2) / wrap.offsetWidth) * 100, y: cell.offsetTop, count: cells[index].count, title: `${day} de ${cells[index].hour}:00 a ${cells[index].hour + 1}:00` });
  }
}
