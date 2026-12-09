import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Símbolo de Nexo Gestión. */
@Component({
  selector: 'nx-brand-mark',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-grid' },
  template: `<img src="icons/nexo-mark.svg" [width]="size()" [height]="size()" alt="" />`,
})
export class BrandMark {
  readonly size = input(22);
}

@Component({
  selector: 'nx-company-logo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'grid flex-none place-items-center font-bold text-white',
    '[style.background]': 'background()',
    '[style.width.px]': "size() === 'sm' ? 28 : 36",
    '[style.height.px]': "size() === 'sm' ? 28 : 36",
    '[style.border-radius.px]': "size() === 'sm' ? 8 : 10",
    '[style.font-size.px]': "size() === 'sm' ? 11 : 13",
    'aria-hidden': 'true',
  },
  template: `{{ initials() }}`,
})
export class CompanyLogo {
  readonly initials = input.required<string>();
  readonly background = input('#2563EB');
  readonly size = input<'sm' | 'md'>('md');
}
