import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { PanelFunnel } from './panel-data';

const count = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** De crear el espacio a usarlo cada semana: cada paso se compara con el anterior. */
@Component({
  selector: 'nx-activation-funnel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host{display:block;min-width:0}
    ol{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:8px}
    li{display:grid;grid-template-columns:minmax(0,1fr) auto;gap:4px 10px;align-items:center;font-size:13px}
    .pc{font-size:12px;color:#5d6680;text-align:right;font-variant-numeric:tabular-nums}.pc b{color:#141a2b;font-weight:500}
    .tr{grid-column:1/-1;height:18px;border-radius:5px;background:#f2f4f8;display:flex;align-items:center;overflow:hidden}
    .tr i{height:100%;border-radius:5px;background:#257de0;flex:none}
    .tr em{font-style:normal;font-size:12px;font-weight:600;color:#141a2b;padding:0 8px}
    .tr i em{color:#fff;display:block;line-height:18px}
    p{font-size:12px;color:#5d6680;background:#fafbfd;border-radius:8px;padding:8px 10px;margin:10px 0 0}
  `,
  template: `
    <ol>
      @for (s of steps(); track s.label) {
        <li><span>{{ s.label }}</span><span class="pc">@if (s.rate !== null) { <b>{{ s.rate }} %</b> del anterior }</span>
          <span class="tr"><i [style.width.%]="s.share">@if (s.share >= 20) { <em>{{ s.value }}</em> }</i>@if (s.share < 20) { <em>{{ s.value }}</em> }</span></li>
      }
    </ol>
    <p>{{ note() }}</p>
  `,
})
export class ActivationFunnel {
  readonly data = input.required<PanelFunnel>();
  protected readonly steps = computed(() => {
    const d = this.data();
    const steps: [string, number][] = [['Espacio creado', d.created], ['Invitación aceptada', d.accepted], ['Primer cliente', d.firstCustomer], ['Primera orden', d.firstOrder], ['Usa Nexo cada semana', d.weekly]];
    return steps.map(([label, value], i) => ({ label, value, share: d.created ? (value / d.created) * 100 : 0, rate: i && steps[i - 1][1] ? Math.round((value / steps[i - 1][1]) * 100) : null }));
  });
  protected readonly note = computed(() => {
    const steps = this.steps();
    if (!steps[0].value) return 'Todavía no hay empresas creadas.';
    const losses = steps.slice(1).map((s, i) => steps[i].value - s.value);
    const lost = Math.max(...losses);
    if (!lost) return 'Todas las empresas completaron cada paso.';
    const expired = this.data().expiredInvitations;
    return 'La mayor pérdida: ' + [
      `${count(lost, 'empresa nunca aceptó', 'empresas nunca aceptaron')} la invitación${expired ? ` (${count(expired, 'vencida', 'vencidas')})` : ''}.`,
      `${count(lost, 'empresa entró pero no registra', 'empresas entraron pero no registran')} ningún cliente.`,
      `${count(lost, 'empresa tiene', 'empresas tienen')} clientes pero ninguna orden.`,
      `${count(lost, 'empresa con órdenes no usó', 'empresas con órdenes no usaron')} Nexo en los últimos 7 días.`,
    ][losses.indexOf(lost)];
  });
}
