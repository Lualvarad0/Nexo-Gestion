import { Injectable, inject } from '@angular/core';
import type { ServiceCustomer, ServiceCustomerHistory } from '../../interfaces/customers';
import type { ImportResult } from '../../interfaces/settings';
import { Api } from '../core';

@Injectable({ providedIn: 'root' })
export class ServiceCustomersApi {
  private readonly api = inject(Api);

  list(search: string) {
    return this.api.get<ServiceCustomer[]>('/service/customers', { search });
  }

  get(id: string) {
    return this.api.get<ServiceCustomerHistory>(`/service/customers/${id}`);
  }

  importFile(body: { csv: string } | { workbook: string }) {
    return this.api.post<ImportResult>('/service/customers/import', body);
  }
}
