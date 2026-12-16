import { ResponsiveTable } from '../../shared/responsive';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { LOCATION_TYPE } from '../../shared/labels';
import type { LocationTypeKey, BranchDto, LocationDto, SaveLocation } from '../../interfaces/stock';
import { Modal } from '../../shared/modal';
import { LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { StockApi } from '../../api/stock';

/** Empresa → sucursales o sedes → bodegas, tiendas y locales. Una bodega es una ubicación, no una empresa. */
@Component({
  selector: 'nx-locations-page',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, Modal, FormsModule, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './locations-page.html',
})
export class LocationsPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(StockApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly typeLabel = LOCATION_TYPE;
  protected readonly types = Object.keys(LOCATION_TYPE) as LocationTypeKey[];
  protected readonly branches = rxResource({ stream: () => this.api.branches() });

  protected readonly editingBranch = signal<BranchDto | 'new' | null>(null);
  protected readonly editingLocation = signal<LocationDto | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly errors = signal<Record<string, string>>({});
  protected readonly error = signal<string | null>(null);

  protected branchForm = { name: '', city: '', address: '', isActive: true, createStore: true };
  protected locationForm: SaveLocation & { thirdParty: boolean } = this.emptyLocation();

  protected openBranch(branch: BranchDto | 'new'): void {
    this.reset();
    this.branchForm = branch === 'new'
      ? { name: '', city: '', address: '', isActive: true, createStore: true }
      : { name: branch.name, city: branch.city ?? '', address: branch.address ?? '', isActive: branch.isActive, createStore: false };
    this.editingBranch.set(branch);
  }

  protected openLocation(location: LocationDto | 'new', branchId?: string): void {
    this.reset();
    this.locationForm = location === 'new'
      ? { ...this.emptyLocation(), branchId: branchId ?? this.branches.value()?.[0]?.id ?? '' }
      : { ...location, thirdParty: !!location.operatedBy };
    this.editingLocation.set(location);
  }

  protected async saveBranch(): Promise<void> {
    const target = this.editingBranch();
    if (!target) return;
    const f = this.branchForm;
    await this.run(
      () => this.api.saveBranch(target === 'new' ? null : target.id, { name: f.name, city: f.city || null, address: f.address || null, isActive: f.isActive, createStore: target === 'new' && f.createStore }),
      target === 'new' ? 'Sucursal agregada.' : 'Sucursal actualizada.',
      () => this.editingBranch.set(null),
    );
  }

  protected async saveLocation(): Promise<void> {
    const target = this.editingLocation();
    if (!target) return;
    const { thirdParty, ...f } = this.locationForm;
    const body: SaveLocation = thirdParty ? f : { ...f, operatedBy: null, operatorTaxId: null, operatorContact: null, operatorEmail: null };
    if (thirdParty && !f.operatedBy?.trim()) {
      this.errors.set({ operatedBy: 'Registra la entidad que opera la bodega.' });
      return;
    }
    await this.run(
      () => this.api.saveLocation(target === 'new' ? null : target.id, body),
      target === 'new' ? `Ubicación ${f.name} agregada.` : 'Ubicación actualizada.',
      () => this.editingLocation.set(null),
    );
  }

  private async run(call: () => ReturnType<StockApi['saveBranch']>, message: string, close: () => void): Promise<void> {
    this.busy.set(true);
    this.reset();
    try {
      await firstValueFrom(call(), { defaultValue: undefined });
      close();
      this.toaster.show(message);
      this.branches.reload();
    } catch (e) {
      const error = e as ApiError;
      this.error.set(error.message);
      this.errors.set(Object.fromEntries(Object.entries(error.errors).map(([k, v]) => [k, v[0]])));
    } finally {
      this.busy.set(false);
    }
  }

  private reset(): void {
    this.errors.set({});
    this.error.set(null);
  }

  private emptyLocation(): SaveLocation & { thirdParty: boolean } {
    return {
      branchId: '', name: '', type: 'Warehouse', address: '', responsible: '', isActive: true,
      operatedBy: '', operatorTaxId: '', operatorContact: '', operatorEmail: '', thirdParty: false,
    };
  }
}
