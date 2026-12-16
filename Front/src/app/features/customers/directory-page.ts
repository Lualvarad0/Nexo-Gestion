import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { COMPANY_SIZE, PERSON_TYPE, SEGMENT } from '../../shared/labels';
import type { CompanySizeKey, SegmentKey } from '../../interfaces/customers';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { FiltersExtra, ListSearch, MobileFilters, ResponsiveTable } from '../../shared/responsive';

import { CustomersApi } from '../../api/customers';

@Component({
  selector: 'nx-directory-page',
  imports: [ResponsiveTable, MobileFilters, ListSearch, FiltersExtra, PageHeader, StatusBadge, EmptyState, Loading, LoadError, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Directorio de clientes" subtitle="Personas naturales y empresas que compran, solicitan servicios o reciben visitas" [icon]="icons.users">
      @if (auth.can('Customers', 'Create')) {
        <button class="btn btn-primary" routerLink="/app/clientes/nuevo"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Registrar cliente</button>
      }
    </nx-page-header>
    <div class="card mb-4 p-3.5" nxMobileFilters>
      <div class="filters mb-0">
        <div class="field min-w-[200px] flex-1" nxListSearch>
          <label for="kq">Buscar</label>
          <input id="kq" class="input" placeholder="Nombre, identificación o contacto" [ngModel]="search()" (ngModelChange)="search.set($event)" />
        </div>
        <div class="field">
          <span class="field-label">Tipo de persona</span>
          <div class="chips" role="group" aria-label="Tipo de persona">
            <button class="chip" [class.on]="!personType()" (click)="personType.set('')">Todos</button>
            <button class="chip" [class.on]="personType() === 'Natural'" (click)="personType.set('Natural')">Persona</button>
            <button class="chip" [class.on]="personType() === 'Legal'" (click)="personType.set('Legal')">Empresa</button>
          </div>
        </div>
        <div class="field">
          <span class="field-label">Tamaño de empresa</span>
          <div class="chips" role="group" aria-label="Tamaño de empresa">
            <button class="chip" [class.on]="!size()" (click)="size.set('')">Todos</button>
            @for (s of sizes; track s) {
              <button class="chip" [class.on]="size() === s" (click)="size.set(s)">{{ sizeLabel[s] }}</button>
            }
          </div>
        </div>
        <div class="field">
          <label for="kr">Relación comercial</label>
          <select id="kr" class="input" [ngModel]="relationship()" (ngModelChange)="relationship.set($event)">
            <option value="">Todas</option>
            @for (r of relationships.value(); track r) {
              <option [value]="r">{{ r }}</option>
            }
          </select>
        </div>
        <div class="field">
          <span class="field-label">Segmento</span>
          <div class="chips" role="group" aria-label="Segmento">
            <button class="chip" [class.on]="!segment()" (click)="segment.set('')">Todos</button>
            @for (s of segments; track s) {
              <button class="chip" [class.on]="segment() === s" (click)="segment.set(s)">{{ segmentLook[s].label }}</button>
            }
          </div>
        </div>
      </div>
    </div>
    <div class="chips mb-4 flex-wrap" role="group" aria-label="Datos del cliente" nxFiltersExtra>
      <button class="chip" [class.on]="incomplete()" [attr.aria-pressed]="incomplete()" (click)="incomplete.set(!incomplete())">Datos incompletos</button>
      <button class="chip" [class.on]="withoutConsent()" [attr.aria-pressed]="withoutConsent()" (click)="withoutConsent.set(!withoutConsent())">Sin consentimiento de WhatsApp</button>
    </div>
    @if (customers.isLoading() && !customers.hasValue()) {
      <nx-loading />
    } @else if (customers.error()) {
      <nx-load-error message="No pudimos cargar los clientes." />
    } @else if (filtered().length) {
      <div class="table-wrap">
        <table class="data" nxResponsiveTable="Clientes">
          <thead><tr><th data-rt="titulo">Cliente</th><th data-rt="secundario">Identificación</th><th data-rt="oculta">Tipo</th><th data-rt="dato" data-rt-icon="briefcase">Relación comercial</th><th data-rt="estado">Segmento</th><th class="num" data-rt="dato" data-rt-icon="dollar">Comprado</th><th class="num" data-rt="dato" data-rt-icon="receipt">Saldo</th></tr></thead>
          <tbody>
            @for (c of filtered(); track c.id) {
              <tr>
                <td data-label="Cliente"><div class="flex items-center gap-3">
                  <span class="grid size-9 shrink-0 place-items-center rounded-lg bg-brand/10 font-bold text-brand" aria-hidden="true"><svg [lucideIcon]="c.personType==='Legal'?icons.building:icons.user"></svg></span>
                  <span><a [routerLink]="['/app/clientes/directorio', c.id]"><b>{{ c.name }}</b></a> @if(c.incomplete){<span class="ml-1 rounded-md bg-amber-50 px-2 py-1 text-xs text-amber-800">Datos incompletos</span>}<span class="sub">{{ c.city ?? '' }}</span></span>
                </div></td>
                <td data-label="Identificación" class="mono">{{ c.idNumber }}</td>
                <td data-label="Tipo"><span>{{ personLabel[c.personType] }}@if (c.size !== 'None') {<span class="sub">{{ sizeLabel[c.size] }} empresa</span>}</span></td>
                <td data-label="Relación">{{ c.relationship }}</td>
                <td data-label="Segmento"><nx-status [look]="segmentLook[c.segment]" /></td>
                <td data-label="Comprado" class="num">{{ c.purchased | currency: 'USD' : 'symbol' : '1.0-0' }}@if (c.lastPurchase) {<span class="sub">Última {{ c.lastPurchase | date: 'dd/MM/yyyy' }}</span>}</td>
                <td data-label="Saldo" class="num" [class.text-warn]="c.balance > 0">{{ c.balance | currency: 'USD' }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else {
      <div class="card">
        <nx-empty [icon]="icons.users" title="Ningún cliente coincide" text="Las clasificaciones se combinan: prueba quitando alguna.">
          <button class="btn btn-secondary" (click)="clear()">Borrar filtros</button>
        </nx-empty>
      </div>
    }

  `,
})
export class DirectoryPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(CustomersApi);

  protected readonly icons = ICONS;
  protected readonly sizes = (Object.keys(COMPANY_SIZE) as CompanySizeKey[]).filter((s) => s !== 'None');
  protected readonly sizeLabel = COMPANY_SIZE;
  protected readonly personLabel = PERSON_TYPE;
  protected readonly segments = Object.keys(SEGMENT) as SegmentKey[];
  protected readonly segmentLook = SEGMENT;

  readonly relacion = input<string>();
  readonly tamano = input<string>();

  protected readonly search = signal('');
  protected readonly personType = signal('');
  protected readonly size = linkedSignal(() => this.tamano() ?? '');
  protected readonly relationship = linkedSignal(() => this.relacion() ?? '');
  protected readonly segment = signal('');

  protected readonly relationships = rxResource({ stream: () => this.api.relationships() });
  protected readonly customers = rxResource({
    params: () => ({ search: this.search(), personType: this.personType(), size: this.size(), relationship: this.relationship(), segment: this.segment() }),
    stream: ({ params }) => this.api.list(params),
  });

  protected readonly incomplete = signal(false);
  protected readonly withoutConsent = signal(false);
  protected readonly filtered = computed(() => (this.customers.value() ?? []).filter(c =>
    (!this.incomplete() || c.incomplete) && (!this.withoutConsent() || !c.acceptsWhatsApp)));

  protected clear(): void {
    this.incomplete.set(false);
    this.withoutConsent.set(false);
    this.search.set('');
    this.personType.set('');
    this.size.set('');
    this.relationship.set('');
    this.segment.set('');
  }

}