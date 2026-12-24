import { ChangeDetectionStrategy, Component, input, signal, computed, Injectable, inject } from '@angular/core';
import { PlatformBrand } from '../../core/platform-brand';

@Injectable({ providedIn: 'root' })
export class BrandVersion { readonly revision = signal(0); }

/** Símbolo de la plataforma: el logo de Marca o, sin él, el de Nexo Gestión. */
@Component({
  selector: 'nx-brand-mark',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-grid' },
  template: `<img [src]="brand.value().logo ?? 'icons/nexo-mark.svg'" [width]="size()" [height]="size()" alt="" />`,
})
export class BrandMark {
  protected readonly brand = inject(PlatformBrand);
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
  template: `@if (source() && failed() !== source()) {
    <img [src]="source()" (error)="failed.set(source())" alt="" style="width:100%;height:100%;object-fit:cover;border-radius:inherit">
  } @else { {{ initials() }} }`,
})
export class CompanyLogo {
  readonly slug = input('');
  private readonly brand = inject(BrandVersion);
  protected readonly failed = signal('');
  protected readonly source = computed(() => this.slug() ? '/api/v1/settings/brand/' + encodeURIComponent(this.slug()) + '?v=' + this.brand.revision() : '');
  readonly initials = input.required<string>();
  readonly background = input('#2563EB');
  readonly size = input<'sm' | 'md'>('md');
}
