import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { injectElementWidth } from '../../../shared/element-width';
import { money, monthName, shortMonth, type PanelMonth } from './panel-data';

const HEIGHT = 200;
const PAD = { right: 14, top: 22, bottom: 26 };

/** Ingreso recurrente de los últimos doce meses: línea con cruz y detalle al pasar, tocar o usar las flechas. */
@Component({
  selector: 'nx-income-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './chart-tip.css',
  styles: `
    :host{display:block;position:relative;min-width:0;height:200px}
    svg{display:block;touch-action:pan-y;border-radius:6px}svg:focus-visible{outline:2px solid #2563eb;outline-offset:2px}
    .ax{font-size:11px;fill:#5d6680}.gl{stroke:#eef0f5}.area{fill:#257de0;opacity:.1}.line{fill:none;stroke:#257de0;stroke-width:2;stroke-linejoin:round}
    .cross{stroke:#141a2b;stroke-dasharray:3 3;opacity:.4}.dot{fill:#257de0;stroke:#fff;stroke-width:2}.last{font-size:12px;font-weight:600;fill:#141a2b}
  `,
  template: `
    @if (chart(); as c) {
      <svg [attr.width]="width()" [attr.height]="height" role="img" tabindex="0" [attr.aria-label]="summary()" (pointermove)="point($event)" (pointerdown)="point($event)"
        (pointerleave)="active.set(null)" (blur)="active.set(null)" (keydown)="key($event)">
        @for (t of c.ticks; track t.value) {
          <line class="gl" [attr.x1]="c.left" [attr.x2]="c.right" [attr.y1]="t.y" [attr.y2]="t.y" /><text class="ax" [attr.x]="c.left - 8" [attr.y]="t.y + 4" text-anchor="end">{{ t.label }}</text>
        }
        @for (p of c.points; track $index) { @if (p.shown) { <text class="ax" [attr.x]="p.x" [attr.y]="height - 6" text-anchor="middle">{{ p.label }}</text> } }
        <path class="area" [attr.d]="c.area" /><path class="line" [attr.d]="c.line" />
        @if (current(); as p) {
          <line class="cross" [attr.x1]="p.x" [attr.x2]="p.x" [attr.y1]="c.top" [attr.y2]="c.bottom" /><circle class="dot" [attr.cx]="p.x" [attr.cy]="p.y" r="5" />
        } @else {
          <circle class="dot" [attr.cx]="c.last.x" [attr.cy]="c.last.y" r="5" /><text class="last" [attr.x]="c.last.x + 4" [attr.y]="c.last.y - 11" text-anchor="end">{{ c.last.value }}</text>
        }
      </svg>
      @if (current(); as p) {
        <div class="tip" [class.l]="p.x < 120" [class.r]="p.x > width() - 120" [style.left.px]="p.x" [style.top.px]="p.y"><b>{{ p.value }}</b> <span>· {{ p.title }}{{ p.change }} · {{ p.companies }}</span></div>
      }
    }
    <p class="sr" aria-live="polite">@if (current(); as p) { {{ p.title }}: {{ p.value }}{{ p.change }} }</p>
  `,
})
export class IncomeChart {
  readonly months = input.required<PanelMonth[]>();
  protected readonly height = HEIGHT;
  protected readonly width = injectElementWidth();
  protected readonly active = signal<number | null>(null);

  protected readonly chart = computed(() => {
    const [w, months] = [this.width(), this.months()];
    if (w < 120 || months.length < 2) return null;
    const max = Math.max(1, ...months.map((m) => m.amount));
    const unit = 10 ** Math.floor(Math.log10(max / 3));
    const step = [1, 2, 2.5, 5, 10].map((n) => n * unit).find((n) => n * 3 >= max) ?? max;
    const ticks = Array.from({ length: Math.ceil(max / step) + 1 }, (_, i) => i * step);
    const labels = ticks.map((t) => money(t));
    const left = Math.max(...labels.map((l) => l.length)) * 6.6 + 12;
    const [right, top, bottom] = [w - PAD.right, PAD.top, HEIGHT - PAD.bottom];
    const y = (v: number) => bottom - (v / ticks[ticks.length - 1]) * (bottom - top);
    const gap = (right - left) / (months.length - 1);
    const every = Math.ceil(30 / gap);
    const points = months.map((m, i) => {
      const change = i ? m.amount - months[i - 1].amount : 0;
      return {
        x: left + i * gap, y: y(m.amount), label: shortMonth(m.month), shown: (months.length - 1 - i) % every === 0, value: money(m.amount), title: `${monthName(m.month)} ${m.year}`,
        change: change ? ` · ${change > 0 ? '+' : ''}${money(change)}` : '', companies: `${m.companies} ${m.companies === 1 ? 'empresa' : 'empresas'}`,
      };
    });
    const line = 'M' + points.map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' L');
    return { left, right, top, bottom, gap, points, line, area: `${line} L${right},${bottom} L${left},${bottom}Z`, last: points[points.length - 1], ticks: ticks.map((value, i) => ({ value, label: labels[i], y: y(value) })) };
  });
  protected readonly current = computed(() => { const i = this.active(); return i === null ? null : this.chart()?.points[i] ?? null; });
  protected readonly summary = computed(() => 'Ingreso recurrente por mes. ' + this.months().map((m) => `${shortMonth(m.month)} ${m.year}: ${money(m.amount)}`).join(', ') + '. Usa las flechas para recorrerlo.');

  protected point(event: PointerEvent): void {
    const c = this.chart();
    if (!c) return;
    const x = event.clientX - (event.currentTarget as Element).getBoundingClientRect().left;
    this.active.set(Math.max(0, Math.min(c.points.length - 1, Math.round((x - c.left) / c.gap))));
  }

  protected key(event: KeyboardEvent): void {
    const last = this.months().length - 1;
    const from = this.active() ?? last;
    const to = { ArrowLeft: from - (this.active() === null ? 0 : 1), ArrowRight: from + 1, Home: 0, End: last }[event.key];
    if (event.key === 'Escape') this.active.set(null);
    if (to === undefined) return;
    event.preventDefault();
    this.active.set(Math.max(0, Math.min(last, to)));
  }
}
