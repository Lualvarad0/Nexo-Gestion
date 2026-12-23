import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';

@Component({
  selector: 'nx-customer-preview',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './customer-preview.css',
  template: `
    <section class="hero2" [class.company]="company()">
      <div class="bg"></div>
      <div class="in">
        <span class="bigav">@if (name()) { {{ initials(name()) }} } @else { <svg [lucideIcon]="company()?icons.building:icons.user"></svg> }</span>
        <div class="hn"><h1>{{ name() || 'Nuevo cliente' }}</h1><p><span class="pill"><svg [lucideIcon]="company()?icons.building:icons.user"></svg>{{ company()?'Empresa':'Persona' }}</span>{{ document() || 'Sin identificación' }}</p></div>
        <div class="tsw" role="radiogroup" aria-label="Tipo de cliente">
          @for (business of [false,true]; track business) {
            <button type="button" role="radio" [class.on]="company()===business" [attr.aria-checked]="company()===business"
              (click)="selected.emit(business)" (keydown.arrowleft)="move($event)" (keydown.arrowright)="move($event)">
              <svg [lucideIcon]="business?icons.building:icons.user"></svg>{{ business?'Empresa':'Persona' }}
            </button>
          }
        </div>
      </div>
      <div class="prog2" aria-live="polite"><span class="tr"><i [style.width.%]="100-missing().length*20"></i></span>
        <span><b>{{5-missing().length}} de 5</b>&nbsp;<span class="mut">datos para facturar</span></span>
        <span class="mut" id="pMiss">{{missing().length?'Falta: '+missing().join(', '):'✓ Listo para facturar'}}</span>
      </div>
    </section>`
})
export class CustomerPreview {
  readonly company = input.required<boolean>();
  readonly name = input.required<string>();
  readonly document = input.required<string>();
  readonly missing = input.required<string[]>();
  readonly selected = output<boolean>();
  readonly icons = ICONS;
  readonly initials = initials;
  move(event: Event) {
    event.preventDefault();
    const button = event.currentTarget as HTMLElement;
    ((button.nextElementSibling ?? button.previousElementSibling) as HTMLElement).focus();
    this.selected.emit(!this.company());
  }
}

export function initials(name: string) {
  return name.trim().split(/\s+/).map(word => word[0]).join('').slice(0,2).toUpperCase();
}
