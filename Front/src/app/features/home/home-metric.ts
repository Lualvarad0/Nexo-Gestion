import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon, type LucideIconData } from '@lucide/angular';

@Component({
  selector: 'nx-home-metric',
  imports: [LucideDynamicIcon, NgTemplateOutlet, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a [routerLink]="link()" [queryParams]="query()">
      @if (owner()) {
        <span class="metric-heading">
          <ng-container [ngTemplateOutlet]="metricIcon" />
          {{ label() }}
        </span>
        <strong class="metric-value">{{ value() }}</strong>
      } @else {
        <ng-container [ngTemplateOutlet]="metricIcon" />
        <span>
          <strong class="metric-value">{{ value() }}</strong>
          <b class="block">{{ label() }}</b>
          @if (hint()) { <span class="metric-hint">{{ hint() }}</span> }
        </span>
      }
      <ng-content />
    </a>
    <ng-template #metricIcon>
      @if (icon(); as glyph) {
        <span class="metric-icon"><svg [lucideIcon]="glyph" aria-hidden="true"></svg></span>
      }
    </ng-template>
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
    :host(.owner-metric) a { position: relative; display: block; padding: 14px; }
    :host(.owner-metric) .metric-heading {
      display: flex;
      align-items: center;
      gap: 8px;
      margin-bottom: 6px;
      font-size: 12px;
      font-weight: 500;
    }
    :host(.owner-metric) .metric-icon { width: 26px; height: 26px; }
    :host(.owner-metric) .metric-icon svg { width: 15px; height: 15px; }
    :host(.owner-metric) .metric-value { font-size: 26px; line-height: 1.15; font-weight: 600; color: var(--color-ink); }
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
  readonly owner = input(false);
  readonly link = input.required<string>();
  readonly query = input<Record<string, string | null>>();
  readonly label = input.required<string>();
  readonly value = input.required<string | number>();
  readonly icon = input<LucideIconData>();
  readonly hint = input('');
}
