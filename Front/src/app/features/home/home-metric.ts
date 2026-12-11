import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon, type LucideIconData } from '@lucide/angular';

@Component({
  selector: 'nx-home-metric',
  imports: [LucideDynamicIcon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a [routerLink]="link()">
      @if (icon(); as glyph) {
        <span class="metric-icon"><svg [lucideIcon]="glyph" aria-hidden="true"></svg></span>
      }
      <span>
        <strong class="metric-value">{{ value() }}</strong>
        <b class="block">{{ label() }}</b>
        @if (hint()) { <span class="metric-hint">{{ hint() }}</span> }
        <ng-content />
      </span>
    </a>
  `,
  styles: `
    :host { display: flex; min-width: 0; }
    a {
      display: flex;
      flex: 1;
      align-items: flex-start;
      gap: calc(var(--spacing) * 2);
      padding: calc(var(--spacing) * 3);
      border: 1px solid var(--tone-border);
      border-radius: var(--radius-md);
      background: var(--tone-bg);
      color: var(--tone-text);
    }
    .metric-icon {
      display: grid;
      flex: none;
      place-items: center;
      width: calc(var(--spacing) * 9);
      height: calc(var(--spacing) * 9);
      border-radius: var(--radius-sm);
      color: white;
      background: var(--tone-solid);
    }
    .metric-icon svg { width: 18px; height: 18px; }
    .metric-value { display: block; font: 750 1.5rem var(--font-display); }
    .metric-hint { display: block; font-size: var(--text-xs); }
    @media (width < 768px) { a { flex-direction: column; } }
  `,
})
export class HomeMetric {
  readonly link = input.required<string>();
  readonly label = input.required<string>();
  readonly value = input.required<string | number>();
  readonly icon = input<LucideIconData>();
  readonly hint = input('');
}
