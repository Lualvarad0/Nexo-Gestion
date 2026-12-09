import { Injectable, inject } from '@angular/core';
import type {
  CompanySettings,
  DataSource,
  ImportResult,
  PrintProfile,
  ServiceTicketOptions,
  TechnicalPreferences,
  PickupReminder,
} from '../../interfaces/settings';
import { Api } from '../core';

@Injectable({ providedIn: 'root' })
export class SettingsApi {
  private readonly api = inject(Api);

  get() {
    return this.api.get<CompanySettings>('/settings');
  }

  printProfile() {
    return this.api.get<PrintProfile>('/settings/print-profile');
  }

  saveSources(customers: DataSource, products: DataSource) {
    return this.api.put<CompanySettings>('/settings/data-sources', { customers, products });
  }

  saveTicket(options: ServiceTicketOptions) {
    return this.api.put<CompanySettings>('/settings/service-ticket', options);
  }

  saveTechnical(ticket: ServiceTicketOptions, technical: TechnicalPreferences) {
    return this.api.put<PrintProfile>('/settings/technical', { ticket, technical });
  }

  saveReminder(template: PickupReminder) {
    return this.api.put<PrintProfile>('/settings/pickup-reminder', template);
  }

  savePayments(methods: string[]) {
    return this.api.put<PrintProfile>('/settings/service-payments', { methods });
  }

  importCsv(entity: 'customers' | 'products', csv: string) {
    return this.api.post<ImportResult>('/settings/import/' + entity, { csv });
  }
}
