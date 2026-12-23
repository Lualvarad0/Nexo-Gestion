import { ApiError } from '../../api/core';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { AuditCategory, AuditEntry } from '../../interfaces/platform';
import { ICONS } from '../../shared/icons';
import { AUDIT_CATEGORY } from '../../shared/labels';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge } from '../../shared/ui';
import { PlatformApi } from '../../api/platform';
import { Pager, pageOf } from './pager';
import { injectMobileList } from '../../shared/responsive';
import { translatePlatformRoles } from '../../shared/platform-role-labels';

@Component({
  selector: 'nx-audit-page',
  imports: [PageHeader, StatusBadge, EmptyState, Loading, LoadError, FormsModule, DatePipe, LucideDynamicIcon, Pager],
  styleUrls: ['./platform.css', './platform-panels.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (!embedded()) { <nx-page-header title="Historial y auditoría" subtitle="Creación de espacios, cambios de estado, invitaciones y accesos de soporte" [icon]="icons.history" /> }
    @if (companyId() && !embedded()) {
      <div class="alert alert-info">
        <svg [lucideIcon]="icons.info" aria-hidden="true"></svg>
        <div>Mostrando solo el espacio <b class="mono">{{ nombre() }}</b>.</div>
        <button class="btn btn-sm btn-secondary" (click)="companyId.set(null)">Ver todos</button>
      </div>
    }
    @if (entries.error()) {
      <nx-load-error [message]="loadErrorMessage(entries.error())"><button class="btn btn-sm btn-secondary" (click)="entries.reload()">Reintentar</button></nx-load-error>
    } @else {
      <section class="pt-card" aria-label="Historial">
        <div class="pt-tools">
          <label class="pt-search">
            <span class="sr-only">Buscar en el historial</span>
            <svg [lucideIcon]="icons.search" aria-hidden="true"></svg>
            <input class="input" type="search" placeholder="Empresa, identificador o persona" [ngModel]="search()" (ngModelChange)="search.set($event)" />
          </label>
          <div class="chips" role="group" aria-label="Tipo de acción">
            @for (c of chips; track c.value) {
              <button class="chip" [class.on]="category() === c.value" [attr.aria-pressed]="category() === c.value" (click)="category.set(c.value)">{{ c.label }}</button>
            }
          </div>
          <span class="pt-count">{{ total() }} {{ total() === 1 ? 'registro' : 'registros' }}</span>
        </div>
        @if (entries.isLoading() && !entries.hasValue()) {
          <nx-loading />
        } @else if (total()) {
          <div class="audit-companies">
            @for (group of visible(); track group.id) {
            <details class="audit-company" [open]="!!companyId()">
              <summary>
                <span class="pt-ico"><svg [lucideIcon]="group.id ? icons.building : icons.shield" aria-hidden="true"></svg></span>
                <span class="audit-company-name"><strong>{{ group.name }}</strong><small>{{ group.entries[0].at | date: 'dd/MM/yyyy · HH:mm' }}</small></span>
                <span class="pt-count">{{ group.entries.length }} {{ group.entries.length === 1 ? 'evento' : 'eventos' }}</span>
                <svg class="audit-chevron" [lucideIcon]="icons.chevronDown" aria-hidden="true"></svg>
              </summary>
              <ol class="audit-timeline">
                @for (a of group.entries; track a.id) {
              <li>
                <span class="pt-ico audit-marker" [class.warn]="a.category === 'Suspension'" [class.ok]="a.category === 'Reactivation'">
                  <svg [lucideIcon]="a.category === 'Security' || a.category === 'SupportAccess' ? icons.shield : icons.history" aria-hidden="true"></svg>
                </span>
                <article class="audit-event">
                  <header>
                    <nx-status [look]="look[a.category]" />
                    <time [attr.datetime]="a.at">{{ a.at | date: 'dd/MM/yyyy · HH:mm' }}</time>
                  </header>
                  <p>{{ translateRoles(a.description) }}</p>
                  <span class="audit-actor"><svg [lucideIcon]="icons.users" aria-hidden="true"></svg>{{ a.userName }}</span>
                </article>
              </li>
                }
              </ol>
            </details>
            }
          </div>
          @if (groups().length > pageSize) {
            <nx-pager [total]="groups().length" [size]="pageSize" [(page)]="page" />
          }
        } @else {
          <nx-empty [icon]="icons.history" title="Sin registros" text="No hay acciones que coincidan con la búsqueda." />
        }
      </section>
    }
  `,
})
export class AuditPage {
  protected loadErrorMessage(error: unknown): string {
    return error instanceof ApiError && error.status === 403 ? error.message : 'No pudimos cargar el historial.';
  }

  private readonly api = inject(PlatformApi);
  protected readonly icons = ICONS;
  protected readonly look = AUDIT_CATEGORY;
  protected translateRoles(value: string): string { return translatePlatformRoles(value); }
  protected readonly chips: { value: AuditCategory | ''; label: string }[] = [
    { value: '', label: 'Todas' },
    { value: 'Administrative', label: 'Altas e invitaciones' },
    { value: 'SupportAccess', label: 'Accesos de soporte' },
    { value: 'Suspension', label: 'Suspensiones' },
    { value: 'Reactivation', label: 'Reactivaciones' },
    { value: 'DataChange', label: 'Cambios de datos' },
    { value: 'Security', label: 'Seguridad y roles' },
  ];

  readonly empresa = input<string>();
  readonly embedded = input(false);
  readonly nombre = input<string>();
  protected readonly companyId = linkedSignal(() => this.empresa() ?? null);
  protected readonly search = signal('');
  protected readonly category = signal<AuditCategory | ''>('');
  protected readonly entries = rxResource({
    params: () => ({ search: this.search(), category: this.category(), companyId: this.companyId() ?? undefined }),
    stream: ({ params }) => this.api.audit(params.search, params.category, params.companyId),
  });
  protected readonly pageSize = 8;
  protected readonly page = linkedSignal({ source: () => [this.search(), this.category(), this.companyId()], computation: () => 0 });
  protected readonly total = computed(() => this.entries.value()?.length ?? 0);
  protected readonly groups = computed(() => {
    const groups = new Map<string | null, { id: string | null; name: string; entries: AuditEntry[] }>();
    for (const entry of this.entries.value() ?? []) {
      const group = groups.get(entry.companyId) ?? {
        id: entry.companyId,
        name: entry.companyName ?? entry.companySlug ?? (entry.companyId ? 'Empresa sin nombre' : 'Plataforma'),
        entries: [],
      };
      group.entries.push(entry);
      groups.set(entry.companyId, group);
    }
    return [...groups.values()];
  });
  protected readonly mobile = injectMobileList();
  protected readonly visible = computed(() => pageOf(this.groups(), this.page(), this.pageSize, this.mobile()));
}
