import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { injectElementWidth } from '../../../shared/element-width';

/** Línea pequeña de tendencia. Se dibuja al ancho real, así el punto final nunca se deforma. */
@Component({
  selector: 'nx-sparkline',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: `
    @if (shape(); as s) {
      <svg [attr.width]="width()" height="34"><path class="area" [attr.d]="s.area" /><path class="line" [attr.d]="s.line" /><circle [attr.cx]="s.x" [attr.cy]="s.y" r="3" /></svg>
    }
  `,
  styles: `:host{display:block;height:34px;min-width:0;overflow:hidden}svg{display:block}.area{fill:#257de0;opacity:.1}.line{fill:none;stroke:#257de0;stroke-width:2;stroke-linejoin:round}circle{fill:#257de0}`,
})
export class Sparkline {
  readonly values = input.required<number[]>();
  protected readonly width = injectElementWidth();
  protected readonly shape = computed(() => {
    const [w, values] = [this.width(), this.values()];
    if (w < 20 || values.length < 2) return null;
    const [min, max] = [Math.min(...values), Math.max(...values)];
    const points = values.map((v, i) => [3 + (i / (values.length - 1)) * (w - 7), max === min ? 27 : 30 - ((v - min) / (max - min)) * 26]);
    const line = 'M' + points.map((p) => p.map((n) => n.toFixed(1)).join(',')).join(' L');
    const [x, y] = points[points.length - 1];
    return { line, area: `${line} L${x.toFixed(1)},34 L3,34Z`, x, y };
  });
}
