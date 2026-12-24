import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { toSignal } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import type { CompanyItem, CompanyPlan, InventoryMode, PlanPayment } from '../../interfaces/platform';
import { BUSINESS_ACTIVITIES, type BusinessActivity } from '../../interfaces/platform/platform-contracts';
import type { CompanyRole } from '../../interfaces/auth';
import { BrandMark } from '../../layout/shared/brand';
import { ICONS } from '../../shared/icons';
import { COMPANY_STATUS, COUNTRIES, INVENTORY_MODE, INVITATION_STATE } from '../../shared/labels';
import { Toaster } from '../../shared/toaster';
import { PageHeader, StatusBadge } from '../../shared/ui';
import { EmailHint, EmailVerification } from './email-check';
import { PlatformApi } from '../../api/platform';

/** Flujo A del prototipo: alta de una empresa cliente e invitación a su propietario. */
@Component({
  selector: 'nx-create-company-page',
  imports: [PageHeader, StatusBadge, FormsModule, RouterLink, LucideDynamicIcon, BrandMark, DatePipe, EmailHint],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './create-company-page.html',
  styleUrl: './create-company-page.css',
})
export class CreateCompanyPage {
  private readonly api = inject(PlatformApi);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly steps = ['Datos de la empresa', 'Inventario', 'Espacio aislado', 'Propietario', 'Invitación', 'Confirmación'];
  protected readonly stepDescriptions = [
    'Identifica a la empresa y registra a la persona de contacto.',
    'Define cómo se administrarán las existencias de la empresa.',
    'Revisa el identificador y el plan antes de crear el espacio.',
    'Elige quién administrará el nuevo espacio.',
    'Revisa el destinatario y personaliza el mensaje de bienvenida.',
  ];
  protected readonly countries = COUNTRIES;
  protected readonly activities = Object.entries(BUSINESS_ACTIVITIES);
  protected readonly plans = toSignal(this.api.plans(), { initialValue: [] });
  protected readonly inventoryModes = Object.entries(INVENTORY_MODE) as [InventoryMode, string][];
  protected readonly inventoryLabel = INVENTORY_MODE;
  protected readonly companyStatus = COMPANY_STATUS;
  protected readonly invitationState = INVITATION_STATE;

  protected readonly step = signal(0);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errors = signal<Record<string, string>>({});
  protected readonly created = signal<CompanyItem | null>(null);
  protected readonly contactCheck = new EmailVerification(this.api);
  protected readonly ownerCheck = new EmailVerification(this.api);
  protected readonly useContactSuggestion = (email: string) => {
    this.data.contactEmail = email;
    void this.contactCheck.check(email);
  };
  protected readonly useOwnerSuggestion = (email: string) => {
    this.data.ownerEmail = email;
    void this.ownerCheck.check(email);
  };

  protected data = {
    name: '',
    legalName: '',
    contactName: '',
    activity: null as BusinessActivity | null,
    contactEmail: '',
    country: 'Ecuador',
    inventoryMode: 'OwnLocations' as InventoryMode,
    operatorName: '',
    operatorTaxId: '',
    operatorContact: '',
    slug: '',
    plan: 'Professional' as CompanyPlan | '',
    payment: 'Trial' as PlanPayment,
    planReason: '',
    ownerName: '',
    ownerEmail: '',
    ownerRole: 'CompanyOwner' as CompanyRole,
    message: '',
  };

  protected async next(): Promise<void> {
    this.error.set(null);
    const d = this.data;
    const errors: Record<string, string> = {};
    switch (this.step()) {
      case 0:
        if (!d.activity) errors['activity'] = 'Selecciona la actividad comercial de la empresa.';
        if (!d.name.trim()) errors['name'] = 'Escribe el nombre comercial.';
        if (!d.legalName.trim()) errors['legalName'] = 'Escribe la razón social.';
        if (!d.contactName.trim()) errors['contactName'] = 'Escribe el nombre del responsable.';
        if (!d.contactEmail.trim()) errors['contactEmail'] = 'Escribe el correo de contacto.';
        else if (!(await this.verify(this.contactCheck, d.contactEmail))) errors['contactEmail'] = 'Revisa el correo de contacto.';
        if (!Object.keys(errors).length) d.slug = suggestSlug(d.name);
        break;
      case 1:
        if (d.inventoryMode !== 'OwnLocations' && !d.operatorName.trim()) errors['operatorName'] = 'Registra la entidad que opera la bodega.';
        break;
      case 2:
        if (!/^[a-z0-9]+(-[a-z0-9]+)*$/.test(d.slug)) errors['slug'] = 'El identificador solo admite minúsculas, números y guiones.';
        if (d.plan && d.payment === 'Courtesy' && !d.planReason.trim()) errors['planReason'] = 'Escribe el motivo: queda en Auditoría.';
        if (!Object.keys(errors).length) return this.createSpace();
        break;
      case 3:
        if (!d.ownerName.trim()) errors['ownerName'] = 'Ingresa el nombre del propietario.';
        if (!d.ownerEmail.trim()) errors['ownerEmail'] = 'Ingresa el correo del propietario.';
        else if (!(await this.verify(this.ownerCheck, d.ownerEmail))) errors['ownerEmail'] = 'Revisa el correo del propietario.';
        break;
      case 4:
        return this.sendInvitation();
    }
    this.errors.set(errors);
    if (!Object.keys(errors).length) this.step.update((s) => s + 1);
  }

  private async verify(check: EmailVerification, email: string): Promise<boolean> {
    this.busy.set(true);
    try {
      return await check.check(email);
    } finally {
      this.busy.set(false);
    }
  }

  protected back(): void {
    this.errors.set({});
    this.step.update((s) => Math.max(0, s - 1));
  }

  protected restart(): void {
    this.contactCheck.reset();
    this.ownerCheck.reset();
    this.created.set(null);
    this.step.set(0);
    this.data = { ...this.data, name: '', legalName: '', activity: null, contactName: '', contactEmail: '', operatorName: '', operatorTaxId: '', operatorContact: '', slug: '', ownerName: '', ownerEmail: '', message: '' };
  }

  private async createSpace(): Promise<void> {
    const d = this.data;
    this.busy.set(true);
    try {
      const availability = await firstValueFrom(this.api.slugAvailability(d.slug));
      if (!availability.available) {
        this.errors.set({ slug: `Ese identificador ya existe. Prueba con ${availability.suggestion}.` });
        return;
      }
      const thirdParty = d.inventoryMode !== 'OwnLocations';
      const company = await firstValueFrom(
        this.api.create({
          name: d.name,
          legalName: d.legalName,
          contactName: d.contactName,
          activity: d.activity,
          contactEmail: d.contactEmail,
          country: d.country,
          inventoryMode: d.inventoryMode,
          operatorName: thirdParty ? d.operatorName : null,
          operatorTaxId: thirdParty ? d.operatorTaxId || null : null,
          operatorContact: thirdParty ? d.operatorContact || null : null,
          slug: d.slug,
          plan: d.plan || null,
          payment: d.payment,
          planReason: d.payment === 'Courtesy' ? d.planReason.trim() : null,
        }),
      );
      if (!company.plan) {
        this.toaster.show(`${company.name} quedó creada sin plan. Asígnale uno para invitar a su propietario.`, 'info');
        await this.router.navigate(['/plataforma/planes'], { queryParams: { plan: 'sin-plan' } });
        return;
      }
      this.created.set(company);
      d.ownerName ||= d.contactName;
      d.ownerEmail ||= d.contactEmail;
      this.errors.set({});
      this.step.set(3);
    } catch (e) {
      this.showError(e as ApiError);
    } finally {
      this.busy.set(false);
    }
  }

  private async sendInvitation(): Promise<void> {
    const company = this.created();
    if (!company) return;
    this.busy.set(true);
    try {
      const d = this.data;
      this.created.set(
        await firstValueFrom(this.api.sendInvitation(company.id, { fullName: d.ownerName, email: d.ownerEmail, role: d.ownerRole, message: d.message || null })),
      );
      this.step.set(5);
    } catch (e) {
      this.showError(e as ApiError);
    } finally {
      this.busy.set(false);
    }
  }

  private showError(error: ApiError): void {
    const fields = Object.fromEntries(Object.entries(error.errors).map(([k, v]) => [k, v[0]]));
    this.errors.set(fields);
    this.error.set(error.message);
  }
}

/** Igual que el backend: «ws-» + nombre sin tildes ni símbolos. */
export function suggestSlug(name: string): string {
  const plain = name
    .trim()
    .toLowerCase()
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-|-$/g, '');
  return `ws-${plain}`;
}
