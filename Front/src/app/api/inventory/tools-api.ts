import { Injectable, inject } from '@angular/core';
import type { RepairStockItem, SaveTool, Tool, ToolPerson } from '../../interfaces/inventory';
import { Api } from '../core';

@Injectable({ providedIn: 'root' })
export class ToolsApi {
  private readonly api = inject(Api);

  list(query: { mine: boolean }) {
    return this.api.get<Tool[]>('/tools', query);
  }

  people() {
    return this.api.get<ToolPerson[]>('/tools/people');
  }

  repairStock() {
    return this.api.get<RepairStockItem[]>('/tools/repair-stock');
  }

  save(id: string | null, body: SaveTool) {
    return id ? this.api.put<void>(`/tools/${id}`, body) : this.api.post<void>('/tools', body);
  }

  delete(id: string) {
    return this.api.delete<void>(`/tools/${id}`);
  }
}
