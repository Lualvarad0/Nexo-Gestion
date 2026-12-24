import { Injectable, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import type { ApiError } from '../../../api/core';
import { PlatformBrand } from '../../../core/platform-brand';
import { AuthStore } from '../../../core/auth/auth-store';
import { SettingsApi, changesIn, type SectionView, type Values } from './settings-data';

/** Lo que se edita en el apartado abierto. Lo comparten la página, que guarda, y el formulario de cada apartado. */
@Injectable()
export class SettingsStore {
  private readonly api = inject(SettingsApi);
  private readonly brand = inject(PlatformBrand);
  private readonly auth = inject(AuthStore);

  readonly section = signal<string | undefined>(undefined);
  readonly loaded = rxResource({ params: () => this.section(), stream: ({ params }) => this.api.values(params) });
  readonly view = linkedSignal<SectionView | undefined>(() => (this.loaded.hasValue() ? this.loaded.value() : undefined));
  readonly draft = linkedSignal<Values>(() => this.view()?.data ?? {});
  /** La clave escrita. La guardada nunca llega al navegador. */
  readonly secret = linkedSignal<SectionView | undefined, string>({ source: () => this.view(), computation: () => '' });
  readonly errors = linkedSignal<string | undefined, Record<string, string[]>>({ source: () => this.section(), computation: () => ({}) });
  readonly changes = computed(() => (this.view() ? changesIn(this.view()!.data, this.draft()) + (this.secret() ? 1 : 0) : 0));
  /** Aumenta con cada guardado, para volver a leer lo que depende de estos valores. */
  readonly saves = signal(0);

  value<T>(name: string): T { return this.draft()[name] as T; }
  text(name: string): string { return String(this.draft()[name] ?? ''); }
  error(name: string): string | null { return this.errors()[name]?.[0] ?? null; }

  set(name: string, value: unknown): void {
    this.draft.update((d) => ({ ...d, [name]: value }));
    this.clear(name);
  }

  typeSecret(value: string): void {
    this.secret.set(value);
    this.clear('secret');
  }

  discard(): void {
    this.draft.set(this.view()?.data ?? {});
    this.secret.set('');
    this.errors.set({});
  }

  async save(password: string): Promise<void> {
    await this.apply(() => firstValueFrom(this.api.save(this.section()!, this.view()!.version, this.draft(), this.secret() || null, password)));
  }

  /** Vuelve a los valores del servidor (.env). */
  async reset(password: string): Promise<void> {
    await this.apply(() => firstValueFrom(this.api.reset(this.section()!, password)));
  }

  private async apply(call: () => Promise<SectionView>): Promise<void> {
    try {
      const view = await call();
      this.errors.set({});
      this.view.set(view);
      this.saves.update((n) => n + 1);
      if (view.section === 'general' || view.section === 'brand') this.brand.load();
      // La página de inicio y las reglas de acceso viajan en la sesión.
      if (view.section === 'preferences' || view.section === 'security') await this.auth.refresh();
    } catch (error) {
      this.errors.set((error as ApiError).errors ?? {});
      throw error;
    }
  }

  private clear(name: string): void {
    if (this.errors()[name]) this.errors.update((all) => Object.fromEntries(Object.entries(all).filter(([key]) => key !== name)));
  }
}
