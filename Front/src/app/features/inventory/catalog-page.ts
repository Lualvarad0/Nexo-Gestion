import { ResponsiveTable, accumulatePages, injectMobileList, LoadMore, MobileFilters, ListSearch } from '../../shared/responsive';
import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { CatalogApi } from '../../api/inventory';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import type { Product, SaveProduct, SortKey } from '../../interfaces/inventory';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';

/** Precio con tarjeta: contado + recargo de la empresa, redondeado a centavos (misma regla que el backend). */
export function cardPrice(cash: number, surchargePercent: number): number {
  return Math.round((cash * (1 + surchargePercent / 100) + Number.EPSILON) * 100) / 100;
}

@Component({
  selector: 'nx-catalog-page',
  imports: [ResponsiveTable, LoadMore, MobileFilters, ListSearch, PageHeader, EmptyState, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './catalog-page.html',
})
export class CatalogPage {
  protected readonly compactList=injectMobileList();
  protected readonly mobileRows=accumulatePages(()=>{
    const chunk=this.list.value()?.page;
    return chunk && {items:chunk.items, first:chunk.page===1};
  });

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(CatalogApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly pageSize = computed(() => this.compactList() ? 10 : 20);

  protected readonly search = signal('');
  protected readonly category = signal('');
  protected readonly supplier = signal('');
  protected readonly source = signal('');
  protected readonly sort = signal<SortKey>('name');
  protected readonly desc = signal(false);
  protected readonly page = linkedSignal({source:this.pageSize, computation:() => 1});

  protected readonly list = rxResource({
    params: () => ({
      search: this.search(),
      category: this.category(),
      supplier: this.supplier(),
      source: this.source(),
      sort: this.sort(),
      desc: this.desc(),
      page: this.page(),
      pageSize: this.pageSize(),
    }),
    stream: ({ params }) => this.api.list(params),
  });

  protected readonly pages = computed(() => Math.max(1, Math.ceil((this.list.value()?.page.total ?? 0) / this.pageSize())));
  protected readonly surcharge = computed(() => this.list.value()?.cardSurchargePercent ?? 6);
  protected readonly columns: { key: SortKey; label: string; num?: boolean }[] = [
    { key: 'code', label: 'Código' },
    { key: 'name', label: 'Producto' },
    { key: 'category', label: 'Categoría' },
    { key: 'supplier', label: 'Proveedor' },
    { key: 'cost', label: 'Costo', num: true },
    { key: 'cashPrice', label: 'Contado', num: true },
  ];

  // Edición
  protected readonly photo = signal<string | null>(null);
  protected readonly photoBusy = signal(false);
  protected readonly photoError = signal<string | null>(null);
  private photoChange?: string;
  private photoRequest = 0;
  protected readonly editing = signal<Product | 'new' | null>(null);
  protected readonly deleting = signal<Product | null>(null);
  protected readonly busy = signal(false);
  protected readonly formErrors = signal<Record<string, string>>({});
  protected readonly formError = signal<string | null>(null);
  protected form: SaveProduct & { manualCard: boolean } = this.empty();

  constructor() {
    const id = inject(ActivatedRoute, { optional: true })?.snapshot.queryParamMap.get('editar');
    if (id && this.auth.can('Inventory', 'Edit')) {
      void firstValueFrom(this.api.get(id)).then(
        product => {
          if (!this.editing()) this.openEdit(product, true);
        },
        error => this.toaster.show(error.message, 'err'),
      );
    }
  }

  protected async choosePhoto(input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.photoError.set(null);
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 10_000_000) {
      this.photoError.set('Selecciona una imagen JPG, PNG o WebP de hasta 10 MB.');
      return;
    }

    const request = ++this.photoRequest;
    this.photoBusy.set(true);
    try {
      const image = await createImageBitmap(file);
      try {
        const ratio = Math.min(1, 900 / Math.max(image.width, image.height));
        const canvas = document.createElement('canvas');
        canvas.width = Math.max(1, Math.round(image.width * ratio));
        canvas.height = Math.max(1, Math.round(image.height * ratio));
        const context = canvas.getContext('2d', { alpha: false });
        if (!context) throw new Error('El navegador no pudo preparar la foto.');
        context.fillStyle = '#fff';
        context.fillRect(0, 0, canvas.width, canvas.height);
        context.drawImage(image, 0, 0, canvas.width, canvas.height);
        let photo = canvas.toDataURL('image/jpeg', 0.82);
        if (photo.length > 600_023) photo = canvas.toDataURL('image/jpeg', 0.56);
        if (photo.length > 600_023) throw new Error('La foto es demasiado grande. Elige otra imagen.');
        if (request !== this.photoRequest) return;
        this.photoChange = photo;
        this.photo.set(photo);
      } finally {
        image.close();
      }
    } catch (error) {
      if (request === this.photoRequest) {
        this.photoError.set(error instanceof Error ? error.message : 'No pudimos leer la foto.');
      }
    } finally {
      if (request === this.photoRequest) this.photoBusy.set(false);
    }
  }

  protected removePhoto(): void {
    this.photoChange = '';
    this.photo.set(null);
    this.photoError.set(null);
  }

  private resetPhoto(): void {
    ++this.photoRequest;
    this.photoChange = undefined;
    this.photo.set(null);
    this.photoError.set(null);
    this.photoBusy.set(false);
  }

  protected setFilter(apply: () => void): void {
    apply();
    this.page.set(1);
  }

  protected toggleSort(key: SortKey): void {
    if (this.sort() === key) this.desc.update((d) => !d);
    else {
      this.sort.set(key);
      this.desc.set(false);
    }
    this.page.set(1);
  }

  protected ariaSort(key: SortKey): 'ascending' | 'descending' | 'none' {
    return this.sort() !== key ? 'none' : this.desc() ? 'descending' : 'ascending';
  }

  protected computedCard(): number {
    return cardPrice(Number(this.form.cashPrice) || 0, this.surcharge());
  }

  protected openNew(): void {
    this.resetPhoto();
    this.form = this.empty();
    this.resetErrors();
    this.editing.set('new');
  }

  protected openEdit(p: Product, photoLoaded = false): void {
    this.resetPhoto();
    this.photo.set(p.photo ?? null);
    this.form = {
      code: p.code,
      name: p.name,
      category: p.category,
      supplier: p.supplier,
      cost: p.cost,
      cashPrice: p.cashPrice,
      cardPrice: p.cardPriceIsManual ? p.cardPrice : null,
      tracksSerial: p.tracksSerial,
      minStock: p.minStock,
      manualCard: p.cardPriceIsManual,
    };
    this.resetErrors();
    this.editing.set(p);
    if (!photoLoaded) {
      const request = this.photoRequest;
      void firstValueFrom(this.api.get(p.id)).then(detail => {
        if (this.editing() === p && request === this.photoRequest && this.photoChange === undefined) {
          this.photo.set(detail.photo ?? null);
        }
      }, error => {
        if (this.editing() === p && request === this.photoRequest) this.photoError.set(error.message);
      });
    }
  }

  protected async save(): Promise<void> {
    const target = this.editing();
    if (!target || this.busy() || this.photoBusy()) return;
    const { manualCard, ...rest } = this.form;
    const body: SaveProduct = {
      ...rest,
      photo: this.photoChange,
      cost: Number(rest.cost),
      cashPrice: Number(rest.cashPrice),
      minStock: Number(rest.minStock),
      cardPrice: manualCard ? Number(rest.cardPrice) : null,
    };
    this.busy.set(true);
    this.resetErrors();
    try {
      if (target === 'new') await firstValueFrom(this.api.create(body));
      else await firstValueFrom(this.api.update(target.id, body));
      this.toaster.show(target === 'new' ? 'Producto creado.' : 'Producto actualizado.');
      this.editing.set(null);
      this.list.reload();
    } catch (e) {
      const error = e as ApiError;
      this.formError.set(error.message);
      this.formErrors.set(Object.fromEntries(Object.entries(error.errors).map(([k, v]) => [k, v[0]])));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(p: Product): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.delete(p.id));
      this.toaster.show(`${p.name} se eliminó del catálogo.`);
      this.deleting.set(null);
      this.list.reload();
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }

  private resetErrors(): void {
    this.formErrors.set({});
    this.formError.set(null);
  }

  private empty(): SaveProduct & { manualCard: boolean } {
    return { code: '', name: '', category: '', supplier: '', cost: 0, cashPrice: 0, cardPrice: null, tracksSerial: false, minStock: 0, manualCard: false };
  }
}
