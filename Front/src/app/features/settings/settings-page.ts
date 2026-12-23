import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { InventorySettings } from '../inventory/workshop/inventory-settings';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom, type Observable } from 'rxjs';
import { SettingsApi } from '../../api/settings';
import { ServiceBoardApi, type BoardSettings } from '../../api/service/service-board-api';
import { canManageTechnicalSettings } from '../../core/auth/guards';
import { AuthStore } from '../../core/auth/auth-store';
import type {
  CompanySettings,
  ImportResult,
  PrintProfile,
  PickupReminder,
  ReviewFee,
  ServiceTicketOptions,
  TechnicalPreferences,
} from '../../interfaces/settings';
import { ICONS } from '../../shared/icons';
import { LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { SERVICE_DEVICE_TYPES } from '../service/device-types';
import { PickupReminderPreview, pickupReminderPresets as presets, renderPickupReminder } from '../service/pickup-reminder';
import { ServiceTicket } from '../service/service-ticket';

import { WhatsAppSettings } from './whatsapp';

const paymentOptions = ['Efectivo', 'Transferencia', 'Tarjeta', 'Cheque'];
const TECHNICAL_TABS = [
  { id: 'ordenes', label: 'Órdenes', icon: ICONS.clipboard },
  { id: 'comprobante', label: 'Comprobante', icon: ICONS.receipt },
  { id: 'recordatorios', label: 'Recordatorios', icon: ICONS.bell },
  { id: 'whatsapp', label: 'WhatsApp', icon: ICONS.phone },
  { id: 'pagos', label: 'Pagos', icon: ICONS.dollar },
] as const;
type TechnicalTab = typeof TECHNICAL_TABS[number]['id'];

function hasSources(company: PrintProfile): company is CompanySettings {
  return 'customerSource' in company && 'productSource' in company;
}

@Component({
  selector: 'nx-settings-page',
  imports: [FormsModule, LucideDynamicIcon, LoadError, Loading, PageHeader, ServiceTicket, PickupReminderPreview, InventorySettings, WhatsAppSettings],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './settings-page.html',
  styles: [`
    .technical-tabs { display: flex; overflow-x: auto; gap: .75rem; border-bottom: 1px solid var(--color-line); margin-bottom: 1rem; }
    .technical-tabs button { display: flex; align-items: center; flex: none; gap: .5rem; padding: .5rem .75rem; min-height: 44px; border-bottom: 2px solid transparent; }
    .technical-tabs button[aria-selected='true'] { font-weight: 600; color: var(--color-brand); border-color: currentColor; }
    .technical-tabs svg, .technical-locked svg { width: 1rem; height: 1rem; }
    .technical-locked { display: inline-flex; gap: .35rem; align-items: center; padding: .25rem .5rem; border-radius: .5rem; background: var(--tone-bg); color: var(--tone-text); }
    .technical-thresholds { display: flex; gap: 2px; height: .5rem; overflow: hidden; border-radius: .5rem; }
    .technical-thresholds span { background: var(--tone-solid); }
  `],
})
export class SettingsPage {
  private readonly api = inject(SettingsApi);
  private readonly board = inject(ServiceBoardApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap);
  protected readonly technicalTabs = TECHNICAL_TABS;
  protected readonly activeTab = computed(() =>
    TECHNICAL_TABS.find(tab => tab.id === this.params()?.get('seccion'))?.id ?? 'comprobante',
  );
  protected readonly auth = inject(AuthStore);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  readonly technical = input(false);
  protected readonly canEdit = computed(() =>
    this.technical() ? canManageTechnicalSettings(this.auth) : this.auth.can('Settings', 'Edit'),
  );
  protected readonly deviceTypes = SERVICE_DEVICE_TYPES;
  protected readonly section = linkedSignal<'sources' | 'ticket' | 'reminders' | 'payments' | 'inventory' | 'orders' | 'whatsapp'>(() =>
    this.technical() ? ({ whatsapp: 'whatsapp', ordenes: 'orders', comprobante: 'ticket', recordatorios: 'reminders', pagos: 'payments' } as const)[this.activeTab()] : 'sources',
  );
  protected readonly orderRules = rxResource({
    params: () => this.technical() ? this.auth.workspace()?.id : undefined,
    stream: () => this.board.settings(),
  });
  protected readonly rulesDraft = linkedSignal(() => this.orderRules.hasValue() ? this.orderRules.value() : null);
  protected readonly rulesValid = computed(() => {
    const rules = this.rulesDraft();
    return !!rules && Number.isInteger(rules.umbralAmbarDias) && rules.umbralAmbarDias >= 1 &&
      Number.isInteger(rules.umbralRojoDias) && rules.umbralRojoDias > rules.umbralAmbarDias && rules.umbralRojoDias <= 365 &&
      Number.isInteger(rules.garantiaDiasDefault) && rules.garantiaDiasDefault >= 0 && rules.garantiaDiasDefault <= 3650;
  });
  protected readonly rulesError = signal('');
  protected readonly canManageService = computed(() => canManageTechnicalSettings(this.auth));
  protected readonly paymentOptions = paymentOptions;
  protected readonly tokens = ['{cliente}', '{equipo}', '{orden}', '{empresa}'];
  protected readonly reminder = linkedSignal<PickupReminder>(() => ({
    ...(this.company()?.technical?.reminder ?? presets.friendly),
  }));
  protected readonly paymentMethods = linkedSignal<string[]>(
    () => this.company()?.technical?.paymentMethods ?? paymentOptions.slice(0, 3),
  );
  protected readonly previewDevice = signal('Impresora');
  protected readonly settings = rxResource({
    params: () => this.technical() === true,
    stream: ({ params }): Observable<CompanySettings | PrintProfile> =>
      params ? this.api.printProfile() : this.api.get(),
  });
  protected readonly busy = signal(false);

  protected selectTechnicalTab(id: TechnicalTab): void {
    void this.router.navigate(['/app/configuracion/servicio-tecnico', id]);
  }

  protected tabKey(event: KeyboardEvent, id: TechnicalTab): void {
    const movement = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
    if (!movement) return;
    event.preventDefault();
    const index = TECHNICAL_TABS.findIndex(item => item.id === id);
    const next = TECHNICAL_TABS[(index + movement + TECHNICAL_TABS.length) % TECHNICAL_TABS.length].id;
    this.selectTechnicalTab(next);
    (event.currentTarget as HTMLElement).parentElement?.querySelector<HTMLElement>('#technical-tab-' + next)?.focus();
  }

  protected updateRule<K extends keyof BoardSettings>(key: K, value: BoardSettings[K]): void {
    this.rulesDraft.update(current => current && { ...current, [key]: value });
  }

  protected async saveRules(): Promise<void> {
    const rules = this.rulesDraft();
    if (!rules || !this.rulesValid() || this.busy()) return;
    this.busy.set(true);
    this.rulesError.set('');
    try {
      this.orderRules.set(await firstValueFrom(this.board.saveSettings(rules)));
      this.toaster.show('Cambios guardados');
    } catch {
      this.rulesError.set('No pudimos guardar las reglas de las órdenes. Revisa los valores e inténtalo de nuevo.');
    } finally {
      this.busy.set(false);
    }
  }
  protected readonly feedback = signal<{ label: string; result: ImportResult } | null>(null);
  protected readonly company = computed(() =>
    this.settings.hasValue() ? this.settings.value() : null,
  );
  protected readonly sources = linkedSignal(() => {
    const company = this.company();
    return company && hasSources(company)
      ? { customers: company.customerSource, products: company.productSource }
      : null;
  });
  protected readonly ticket = linkedSignal(() => {
    const company = this.company();
    return company ? { ...company.serviceTicket } : null;
  });
  protected readonly preferences = linkedSignal<TechnicalPreferences>(() => {
    const preferences = this.company()?.technical;
    return preferences
      ? { ...preferences, deviceFees: [...preferences.deviceFees] }
      : { generalReviewFee: null, deviceFees: [], ticketLogo: null };
  });
  protected readonly preview = computed<PrintProfile | null>(() => {
    const company = this.company();
    const ticket = this.ticket();
    return company && ticket
      ? { ...company, serviceTicket: ticket, technical: this.preferences() }
      : null;
  });
  protected readonly feesValid = computed(() => {
    const { generalReviewFee, deviceFees } = this.preferences();
    const types = deviceFees.map((fee) => fee.deviceType.trim().toLowerCase());
    const valid = (amount: number) => Number.isFinite(amount) && amount >= 0 && amount <= 999999.99;
    return (
      (this.preferences().serviceVat ?? 15) >= 0 && (this.preferences().serviceVat ?? 15) <= 100 &&
      (generalReviewFee === null || valid(generalReviewFee)) &&
      types.every(Boolean) &&
      new Set(types).size === types.length &&
      deviceFees.every((fee) => valid(fee.amount))
    );
  });

  protected setVat(rate: number | null): void {
    this.preferences.update(value => ({ ...value, serviceVat: rate ?? 15 }));
  }

  protected setGeneralFee(amount: number | null): void {
    this.preferences.update((value) => ({ ...value, generalReviewFee: amount }));
  }

  protected addFee(): void {
    this.preferences.update((value) => ({
      ...value,
      deviceFees: [...value.deviceFees, { deviceType: '', amount: 0 }],
    }));
  }

  protected updateFee(index: number, change: Partial<ReviewFee>): void {
    this.preferences.update((value) => ({
      ...value,
      deviceFees: value.deviceFees.map((fee, row) => (row === index ? { ...fee, ...change } : fee)),
    }));
  }

  protected removeFee(index: number): void {
    this.preferences.update((value) => ({
      ...value,
      deviceFees: value.deviceFees.filter((_, row) => row !== index),
    }));
  }

  protected setLogo(logo: string | null): void {
    this.preferences.update((value) => ({ ...value, ticketLogo: logo }));
  }

  protected chooseLogo(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type) || file.size > 300 * 1024) {
      this.toaster.show('Elige una imagen PNG, JPG o WebP de hasta 300 KB.', 'err');
      return;
    }
    const reader = new FileReader();
    reader.onload = () => {
      if (typeof reader.result === 'string') this.setLogo(reader.result);
    };
    reader.onerror = () => this.toaster.show('No pudimos leer la imagen.', 'err');
    reader.readAsDataURL(file);
  }

  protected chooseReminder(preset: keyof typeof presets): void {
    this.reminder.set({ ...presets[preset] });
  }

  protected updateReminder(field: keyof PickupReminder, value: string): void {
    this.reminder.update((template) => ({ ...template, [field]: value }));
  }

  protected renderExample(text: string): string {
    return renderPickupReminder(text, {
      cliente: 'Cliente de ejemplo',
      equipo: 'Impresora',
      orden: 'ST-001',
      empresa: this.company()?.name ?? 'Tu empresa',
    });
  }

  protected saveReminder(): void {
    const template = this.reminder();
    if (!this.canManageService() || !template.subject.trim() || !template.body.trim()) return;
    void this.run(async () => {
      const saved = await firstValueFrom(this.api.saveReminder(template));
      this.reminder.set(saved.technical?.reminder ?? template);
      this.toaster.show('Plantilla de recordatorio guardada.');
    });
  }

  protected togglePayment(method: string, checked: boolean): void {
    this.paymentMethods.update((methods) =>
      checked ? [...methods, method] : methods.filter((item) => item !== method),
    );
  }

  protected saveFees(): void {
    if (!this.canManageService() || !this.feesValid()) return;
    const { generalReviewFee, deviceFees } = this.preferences();
    void this.run(async () => {
      const current = await firstValueFrom(this.api.printProfile());
      const saved = await firstValueFrom(this.api.saveTechnical(current.serviceTicket, {
        serviceVat: this.preferences().serviceVat ?? 15, generalReviewFee, deviceFees, ticketLogo: current.technical?.ticketLogo ?? null,
      }));
      const technical = saved.technical;
      if (!technical) throw new Error('No pudimos confirmar las tarifas guardadas.');
      this.preferences.update(value => ({
        ...value, generalReviewFee: technical.generalReviewFee, deviceFees: technical.deviceFees,
      }));
      this.toaster.show('Tarifas de revisión guardadas.');
    });
  }

  protected saveWorkshopFocus(): void {
    if (!this.canManageService()) return;
    const workshopFocus = this.preferences().workshopFocus ?? 'General';
    void this.run(async () => {
      const current = await firstValueFrom(this.api.printProfile());
      const saved = await firstValueFrom(this.api.saveTechnical(current.serviceTicket, {
        generalReviewFee: current.technical?.generalReviewFee ?? null,
        deviceFees: current.technical?.deviceFees ?? [],
        ticketLogo: current.technical?.ticketLogo ?? null,
        workshopFocus,
      }));
      this.preferences.update(value => ({ ...value, workshopFocus: saved.technical?.workshopFocus ?? 'General' }));
      this.toaster.show('Enfoque del taller guardado.');
    });
  }

  protected savePayments(): void {
    if (!this.canManageService() || !this.paymentMethods().length) return;
    void this.run(async () => {
      const saved = await firstValueFrom(this.api.savePayments(this.paymentMethods()));
      this.paymentMethods.set(saved.technical?.paymentMethods ?? this.paymentMethods());
      this.toaster.show('Formas de pago guardadas.');
    });
  }

  protected saveSources(): void {
    const sources = this.sources();
    if (!sources) return;
    void this.run(async () => {
      const saved = await firstValueFrom(this.api.saveSources(sources.customers, sources.products));
      this.sources.set({ customers: saved.customerSource, products: saved.productSource });
      this.toaster.show('Fuentes de información guardadas.');
    });
  }

  protected updateTicket<K extends keyof ServiceTicketOptions>(
    field: K,
    value: ServiceTicketOptions[K],
  ): void {
    this.ticket.update((ticket) => (ticket ? { ...ticket, [field]: value } : null));
  }

  protected saveTicket(): void {
    const ticket = this.ticket();
    if (!ticket?.title.trim()) return;
    void this.run(async () => {
      const current = this.technical() ? (await firstValueFrom(this.api.printProfile())).technical : null;
      const saved = this.technical()
        ? await firstValueFrom(this.api.saveTechnical(ticket, {
            generalReviewFee: current?.generalReviewFee ?? null,
            deviceFees: current?.deviceFees ?? [],
            ticketLogo: this.preferences().ticketLogo,
          }))
        : await firstValueFrom(this.api.saveTicket(ticket));
      if (this.technical() && saved.technical) this.setLogo(saved.technical.ticketLogo);
      this.ticket.set(saved.serviceTicket);
      this.toaster.show('Plantilla del comprobante guardada.');
    });
  }

  protected importFile(entity: 'customers' | 'products', input: HTMLInputElement): void {
    const file = input.files?.[0];
    if (!file) return;
    input.value = '';
    if (file.size > 2_000_000) {
      this.toaster.show('El archivo supera 2 MB.', 'err');
      return;
    }
    this.feedback.set(null);
    void this.run(async () => {
      const result = await firstValueFrom(this.api.importCsv(entity, await file.text()));
      this.feedback.set({ label: entity === 'customers' ? 'Clientes' : 'Productos', result });
    });
  }

  private async run(action: () => Promise<void>): Promise<void> {
    if (!this.canEdit() || this.busy()) return;
    this.busy.set(true);
    try {
      await action();
    } catch (error) {
      this.toaster.show(
        error instanceof Error ? error.message : 'No se pudo completar la solicitud.',
        'err',
      );
    } finally {
      this.busy.set(false);
    }
  }
}
