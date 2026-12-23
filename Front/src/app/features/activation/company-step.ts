import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import type { ApiError } from '../../api/core';
import { RECEIPT_FORMATS } from '../../api/service/intake-api';
import { AuthStore } from '../../core/auth/auth-store';
import { BUSINESS_ACTIVITIES } from '../../interfaces/platform/platform-contracts';
import { BrandVersion } from '../../layout/shared/brand';
import { ICONS } from '../../shared/icons';
import { Loading } from '../../shared/ui';
import { checkDocument, inferDocument } from '../customers/identification';
import { ActivationShell } from './activation-shell';
import { OnboardingApi } from './onboarding-api';

const MAX_LOGO = 2 * 1024 * 1024;

/** Paso 2, solo para el propietario: datos que salen en los documentos de la empresa. */
@Component({
  selector: 'nx-company-step',
  imports: [ActivationShell, Loading, LucideDynamicIcon, ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./activation-form.css', './company-step.css'],
  templateUrl: './company-step.html',
})
export class CompanyStep {
  private readonly api = inject(OnboardingApi);
  private readonly auth = inject(AuthStore);
  private readonly brand = inject(BrandVersion);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly formats = RECEIPT_FORMATS;
  protected readonly activities = Object.entries(BUSINESS_ACTIVITIES).map(([value, label]) => ({ value, label }));

  protected readonly context = rxResource({ stream: () => this.api.context() });
  protected readonly company = rxResource({ stream: () => this.api.company() });
  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [Validators.required, Validators.maxLength(120)]],
    taxId: '',
    legalName: ['', [Validators.required, Validators.maxLength(160)]],
    city: '',
    phone: '',
    address: '',
    activity: ['', Validators.required],
    receiptFormat: 'a5',
  });
  private readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  /** undefined: sin cambios. null: se quitó. */
  protected readonly newLogo = signal<string | null | undefined>(undefined);
  protected readonly logo = computed(() => {
    const changed = this.newLogo();
    return changed === undefined ? (this.company.hasValue() ? this.company.value().logo : null) : changed;
  });
  protected readonly logoError = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected readonly ruc = computed(() => {
    const number = this.value().taxId ?? '';
    if (!number) return { ok: true, tone: '', text: 'Puedes completarlo después, pero sale en tus documentos.' };
    if (number.length < 13) {
      const missing = 13 - number.length;
      return { ok: false, tone: 'bad', text: missing === 1 ? 'Falta 1 dígito' : `Faltan ${missing} dígitos` };
    }
    const kind = inferDocument(number);
    if (kind !== 'Ruc' && kind !== 'RucNatural') return { ok: false, tone: 'bad', text: 'Revisa el RUC.' };
    const check = checkDocument(kind, number);
    if (!check.valida) return { ok: false, tone: 'bad', text: check.mensaje ?? 'Revisa el RUC.' };
    if (check.advertencia) return { ok: true, tone: '', text: 'No pudimos comprobar el dígito verificador. Algunos RUC recientes no lo cumplen: confirma que esté bien escrito.' };
    return { ok: true, tone: 'good', text: kind === 'Ruc' ? 'RUC de sociedad válido' : 'RUC de persona natural válido' };
  });
  protected readonly ready = computed(() => {
    const value = this.value();
    return !!value.name?.trim() && !!value.legalName?.trim() && !!value.activity && this.ruc().ok;
  });

  constructor() {
    let filled = false;
    effect(() => {
      if (filled || !this.company.hasValue()) return;
      filled = true;
      const { name, taxId, legalName, city, phone, address, activity, receiptFormat } = this.company.value();
      this.form.setValue({ name, taxId, legalName, city, phone, address, activity: activity ?? '', receiptFormat });
    });
  }

  protected onlyDigits(input: HTMLInputElement): void {
    this.form.controls.taxId.setValue(input.value.replace(/\D/g, '').slice(0, 13));
  }

  protected choose(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (!['image/png', 'image/jpeg'].includes(file.type) || file.size > MAX_LOGO) {
      this.logoError.set('Elige una imagen PNG o JPG de hasta 2 MB.');
      return;
    }
    this.logoError.set('');
    const reader = new FileReader();
    reader.onload = () => this.newLogo.set(reader.result as string);
    reader.onerror = () => this.logoError.set('No pudimos leer la imagen. Prueba con otra.');
    reader.readAsDataURL(file);
  }

  protected next(): Promise<boolean> {
    return this.router.navigateByUrl('/bienvenida/avisos');
  }

  protected async save(): Promise<void> {
    if (this.busy() || !this.ready()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const logo = this.newLogo();
      await firstValueFrom(this.api.saveCompany({ ...this.form.getRawValue(), logo: logo ?? null, removeLogo: logo === null }));
      if (logo !== undefined) this.brand.revision.update((n) => n + 1);
      // El nombre de la empresa viaja en la sesión.
      await this.auth.refresh();
      await this.next();
    } catch (e) {
      this.error.set((e as ApiError).message);
    } finally {
      this.busy.set(false);
    }
  }
}
