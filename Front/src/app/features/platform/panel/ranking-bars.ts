import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { COMPANY_STATUS } from '../../../shared/labels';
import type { PanelCompany } from './panel-data';

/** Empresas con más órdenes en el periodo, con el detalle al pasar o enfocar cada barra. */
@Component({
  selector: 'nx-ranking-bars',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './chart-tip.css',
  styles: `
    :host{display:block;min-width:0;container-type:inline-size}
    ul{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:3px}
    a{position:relative;display:grid;grid-template-columns:minmax(0,130px) minmax(0,1fr) minmax(28px,auto);gap:10px;align-items:center;font-size:13px;color:#141a2b;text-decoration:none;padding:5px 0;border-radius:6px}
    a:focus-visible{outline:2px solid #2563eb;outline-offset:2px}
    .nm{white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.tr{height:12px;background:#f2f4f8;border-radius:4px;overflow:hidden}.tr i{display:block;height:100%;min-width:3px;border-radius:0 4px 4px 0;background:#257de0}
    a:hover .tr i,a:focus-visible .tr i{background:#1b64be}.v{text-align:right;font-variant-numeric:tabular-nums;font-weight:500}
    .tip{left:50%;top:6px}
    @container (max-width:360px){a{grid-template-columns:minmax(0,100px) minmax(0,1fr) minmax(24px,auto)}}
  `,
  template: `
    <ul>
      @for (c of rows(); track c.id) {
        <li><a [routerLink]="['/plataforma/empresas', c.id]" [attr.aria-label]="c.name + ': ' + c.text" (pointerenter)="active.set(c.id)" (pointerleave)="active.set(null)" (focus)="active.set(c.id)" (blur)="active.set(null)">
          <span class="nm">{{ c.name }}</span><span class="tr"><i [style.width.%]="c.share"></i></span><span class="v">{{ c.orders }}</span>
          @if (active() === c.id) { <span class="tip" role="presentation"><b>{{ c.name }}</b> · {{ c.text }}</span> }
        </a></li>
      }
    </ul>
  `,
})
export class RankingBars {
  readonly companies = input.required<PanelCompany[]>();
  protected readonly active = signal<string | null>(null);
  protected readonly rows = computed(() => {
    const max = Math.max(1, ...this.companies().map((c) => c.orders));
    return this.companies().map((c) => ({
      ...c, share: (c.orders / max) * 100,
      text: `${c.orders} ${c.orders === 1 ? 'orden' : 'órdenes'} · ${c.users} ${c.users === 1 ? 'usuario' : 'usuarios'}${c.status === 'Active' ? '' : ' · ' + COMPANY_STATUS[c.status].label.toLowerCase()}`,
    }));
  });
}
