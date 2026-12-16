import { ResponsiveTable } from '../../shared/responsive';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { COMPANY_SIZE, PERSON_TYPE } from '../../shared/labels';
import type { CompanySizeKey, PersonTypeKey, NamedValue } from '../../interfaces/customers';
import { Modal } from '../../shared/modal';
import { LoadError, Loading, PageHeader, Toaster } from '../../shared/ui';
import { CustomersApi } from '../../api/customers';

@Component({
  selector: 'nx-segments-page',
  imports: [ResponsiveTable, PageHeader, Loading, LoadError, Modal, FormsModule, RouterLink, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nx-page-header title="Segmentos" subtitle="Clasificaciones independientes que se combinan: tipo de persona, tamaño de empresa y relación comercial" [icon]="icons.grid">
      @if (auth.can('Customers', 'Edit')) {
        <button class="btn btn-primary" (click)="adding.set(true)"><svg [lucideIcon]="icons.plus" aria-hidden="true"></svg>Agregar segmento</button>
      }
    </nx-page-header>
    @if (data.isLoading() && !data.hasValue()) {
      <nx-loading />
    } @else if (data.error()) {
      <nx-load-error message="No pudimos cargar los segmentos." />
    } @else if (data.value(); as d) {
      <div class="mb-4 grid grid-cols-3 gap-4 max-lg:grid-cols-1">
        <section class="card"><div class="card-hd"><h3>Tipo de persona</h3></div><div class="card-bd">
          @for (v of d.byPersonType; track v.name) {
            <div class="mb-2.5 grid grid-cols-[minmax(0,130px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]"><span>{{ personName(v.name) }}</span><div class="bar"><i [style.width.%]="pct(v, d.byPersonType)"></i></div><b class="num">{{ v.value }}</b></div>
          }
        </div></section>
        <section class="card"><div class="card-hd"><h3>Tamaño de empresa</h3></div><div class="card-bd">
          @for (v of d.bySize; track v.name) {
            <div class="mb-2.5 grid grid-cols-[minmax(0,130px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]"><span>{{ sizeName(v.name) }}</span><div class="bar"><i [style.width.%]="pct(v, d.bySize)"></i></div><b class="num">{{ v.value }}</b></div>
          }
        </div></section>
        <section class="card"><div class="card-hd"><h3>Relación comercial</h3></div><div class="card-bd">
          @for (v of d.byRelationship; track v.name) {
            <div class="mb-2.5 grid grid-cols-[minmax(0,130px)_minmax(0,1fr)_auto] items-center gap-2.5 text-[13px]"><span class="truncate">{{ v.name }}</span><div class="bar"><i [style.width.%]="pct(v, d.byRelationship)"></i></div><b class="num">{{ v.value }}</b></div>
          }
        </div></section>
      </div>
      <section class="card">
        <div class="card-hd"><h3>Combinaciones: relación comercial × tamaño</h3></div>
        <div class="overflow-x-auto">
          <div class="hidden max-[769px]:block p-4 font-semibold">Total de clientes · {{ totalClients() }}</div>
          <table class="data" nxResponsiveTable="Clientes por segmento">
            <thead><tr><th data-rt="titulo" data-rt-icon="users">Relación</th>@for (s of sizes; track s) {<th class="num" data-rt="dato">{{ sizeLabel[s] }}</th>}<th class="num" data-rt="dato">Persona natural</th></tr></thead>
            <tbody>
              @for (r of d.relationships; track r) {
                <tr>
                  <td><b>{{ r }}</b></td>
                  @for (s of sizes; track s) {
                    @let n = count(r, s);
                    <td class="num">
                      @if (n) {
                        <a class="btn btn-sm btn-ghost" routerLink="/app/clientes/directorio" [queryParams]="{ relacion: r, tamano: s }">{{ n }}</a>
                      } @else {
                        0
                      }
                    </td>
                  }
                  <td class="num">{{ count(r, null) }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <p class="small muted px-5">Ejemplo: Distribuidora El Ahorro es persona jurídica, empresa grande y distribuidor a la vez.</p>
      </section>
    }
    @if (adding()) {
      <nx-modal title="Agregar segmento comercial" (closed)="adding.set(false)">
        <div class="field"><label for="rl1">Nombre del segmento</label><input id="rl1" class="input" placeholder="Ej.: Cliente corporativo" [(ngModel)]="name" /></div>
        <ng-container footer>
          <button class="btn btn-secondary" (click)="adding.set(false)">Cancelar</button>
          <button class="btn btn-primary" [disabled]="!name.trim()" (click)="add()">Agregar</button>
        </ng-container>
      </nx-modal>
    }
  `,
})
export class SegmentsPage {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(CustomersApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly sizes: CompanySizeKey[] = ['Micro', 'Small', 'Medium', 'Large'];
  protected readonly sizeLabel = COMPANY_SIZE;
  protected readonly personLabel: Record<PersonTypeKey, string> = PERSON_TYPE;
  protected readonly data = rxResource({ stream: () => this.api.segments() });
  protected readonly adding = signal(false);
  protected name = '';

  protected personName(name: string): string {
    return this.personLabel[name as PersonTypeKey] ?? name;
  }

  protected sizeName(name: string): string {
    return this.sizeLabel[name as CompanySizeKey] ?? name;
  }

  protected pct(v: NamedValue, all: NamedValue[]): number {
    return (v.value / Math.max(1, ...all.map((x) => x.value))) * 100;
  }

  protected totalClients(): number {
    return this.data.value()?.matrix.reduce((sum, entry) => sum + entry.count, 0) ?? 0;
  }

  protected count(relationship: string, size: CompanySizeKey | null): number {
    return this.data.value()?.matrix.find((m) => m.relationship === relationship && (size === null ? m.natural : m.size === size))?.count ?? 0;
  }

  protected async add(): Promise<void> {
    try {
      await firstValueFrom(this.api.addRelationship(this.name), { defaultValue: undefined });
      this.toaster.show('Segmento agregado. Ya puedes asignarlo a clientes.');
      this.adding.set(false);
      this.name = '';
      this.data.reload();
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    }
  }
}
