import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type {
  BranchDto,
  CountDetail,
  CountItem,
  InventoryOptions,
  Movement,
  MovementsQuery,
  ProductOutflow,
  ProductStock,
  SaveBranch,
  SaveCountLine,
  SaveLocation,
  StartCount,
  StockEntry,
  StockExit,
  StockQuery,
  StockRow,
  StockSummary,
  StockTransfer,
} from '../../interfaces/stock';

@Injectable({ providedIn: 'root' })
export class StockApi {
  private readonly api = inject(Api);

  options() {
    return this.api.get<InventoryOptions>('/inventory/options');
  }

  /** Productos y ubicaciones para formularios de compras, pedidos y ventas (no exige permiso de inventario). */
  lookups() {
    return this.api.get<InventoryOptions>('/lookups/inventory');
  }

  branches() {
    return this.api.get<BranchDto[]>('/inventory/branches');
  }

  saveBranch(id: string | null, body: SaveBranch) {
    return id
      ? this.api.put<void>(`/inventory/branches/${id}`, body)
      : this.api.post<void>('/inventory/branches', body);
  }

  saveLocation(id: string | null, body: SaveLocation) {
    return id
      ? this.api.put<void>(`/inventory/locations/${id}`, body)
      : this.api.post<void>('/inventory/locations', body);
  }

  summary(branchId?: string) {
    return this.api.get<StockSummary>('/inventory/stock/summary', { branchId });
  }

  stock(query: StockQuery) {
    return this.api.get<StockRow[]>('/inventory/stock', query);
  }

  outflows(year: number, month: number) {
    return this.api.get<ProductOutflow[]>('/inventory/stock/outflows', { year, month });
  }

  product(id: string) {
    return this.api.get<ProductStock>(`/inventory/products/${id}`);
  }

  movements(query: MovementsQuery) {
    return this.api.get<Movement[]>('/inventory/movements', query);
  }

  entry(body: StockEntry) {
    return this.api.post<void>('/inventory/entries', body);
  }

  exit(body: StockExit) {
    return this.api.post<void>('/inventory/exits', body);
  }

  transfer(body: StockTransfer) {
    return this.api.post<void>('/inventory/transfers', body);
  }

  counts() {
    return this.api.get<CountItem[]>('/inventory/counts');
  }

  count(id: string) {
    return this.api.get<CountDetail>(`/inventory/counts/${id}`);
  }

  startCount(body: StartCount) {
    return this.api.post<string>('/inventory/counts', body);
  }
  beginCount(id: string) {
    return this.api.post<void>(`/inventory/counts/${id}/begin`);
  }
  cancelCount(id: string, reason: string) {
    return this.api.post<void>(`/inventory/counts/${id}/cancel`, { reason });
  }

  saveCountLines(id: string, lines: SaveCountLine[]) {
    return this.api.put<void>(`/inventory/counts/${id}/lines`, { lines });
  }

  submitCount(id: string) {
    return this.api.post<void>(`/inventory/counts/${id}/submit`);
  }

  approveCount(id: string) {
    return this.api.post<void>(`/inventory/counts/${id}/approve`);
  }
}
