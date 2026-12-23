import { ResponsiveTable, MobileFilters, ListSearch } from '../../../shared/responsive';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import {
  LucideBan, LucideDynamicIcon, LucideEllipsis, LucideHammer, LucideHistory, LucidePencil, LucidePlus, LucideSearch, LucideWrench,
} from '@lucide/angular';
import { type Observable, firstValueFrom } from 'rxjs';
import { WorkshopApi } from '../../../api/inventory/workshop-api';
import type { LoanDestination, ToolHistory, ToolRow } from '../../../interfaces/inventory/workshop-contracts';
import { ConfirmDialogService } from '../../../shared/confirm-dialog';
import { Modal } from '../../../shared/modal';
import { EmptyState, LoadError, Loading, Toaster } from '../../../shared/ui';
import { DESTINATION_LABEL, initials, shortDay, todayIso, toolLook } from './inventory-format';
import { errorText, InventoryState } from './inventory-state';
import { DateField } from '../../../shared/date';

type Status = '' | 'disponibles' | 'prestadas' | 'mantenimiento' | 'vencidas';
type Dialog =
  | { kind: 'lend'; tool: ToolRow; userId: string; destination: LoanDestination; due: string }
  | { kind: 'return'; tool: ToolRow; condition: string; notes: string }
  | { kind: 'maintenance-in'; tool: ToolRow; next: string }
  | { kind: 'maintenance-out'; tool: ToolRow; notes: string }
  | { kind: 'retire'; tool: ToolRow; reason: string }
  | { kind: 'edit'; tool: ToolRow | null; code: string; name: string; category: string; location: string; next: string }
  | { kind: 'history'; tool: ToolRow };

/** Pestaña «Herramientas»: préstamos, devoluciones, mantenimiento y baja (nunca se borran). */
@Component({
  selector: 'nx-tools-tab',
  imports: [DateField, ResponsiveTable, MobileFilters, ListSearch, FormsModule, LucideDynamicIcon, Modal, EmptyState, Loading, LoadError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  host: { '(document:keydown.escape)': 'menu.set(null)', '(document:click)': 'menu.set(null)' },
  templateUrl: './tools-tab.html',
})
export class ToolsTab {

  protected readonly state = inject(InventoryState);
  private readonly api = inject(WorkshopApi);
  private readonly toaster = inject(Toaster);
  private readonly confirm = inject(ConfirmDialogService);
  protected readonly i = {
    hammer: LucideHammer.icon, wrench: LucideWrench.icon, search: LucideSearch.icon, more: LucideEllipsis.icon, history: LucideHistory.icon,
    edit: LucidePencil.icon, ban: LucideBan.icon, plus: LucidePlus.icon,
  };
  protected readonly look = toolLook;
  protected readonly initials = initials;
  protected readonly day = shortDay;
  protected readonly destinations = Object.entries(DESTINATION_LABEL) as [LoanDestination, string][];
  protected readonly conditions = ['Bueno', 'Con desgaste', 'Dañada', 'Incompleta'];

  protected readonly status = signal<Status>('');
  protected readonly q = signal('');
  protected readonly menu = signal<string | null>(null);
  protected readonly dialog = signal<Dialog | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly today = todayIso();

  protected readonly view = rxResource({
    params: () => ({ estado: this.status(), v: this.state.version() }),
    stream: ({ params }) => this.api.tools(params.estado),
  });
  protected readonly rows = computed(() => {
    const term = this.q().trim().toLocaleLowerCase();
    const items = this.view.hasValue() ? this.view.value().items : [];
    return term ? items.filter((t) => [t.nombre, t.codigo, t.categoria, t.responsable ?? ''].some((x) => x.toLocaleLowerCase().includes(term))) : items;
  });
  protected readonly canManage = computed(() => this.view.hasValue() && this.view.value().gestionar);
  protected readonly me = computed(() => (this.view.hasValue() ? this.view.value().yo : null));

  protected readonly history = rxResource({
    params: () => { const d = this.dialog(); return d?.kind === 'history' ? d.tool.id : undefined; },
    stream: ({ params }) => this.api.toolHistory(params),
  });

  protected historyValue(): ToolHistory | null { return this.history.hasValue() ? this.history.value() : null; }

  /** El técnico solo presta o recibe herramientas a su nombre. */
  protected mayLend(): boolean { return this.canManage() || !!this.me(); }
  protected mayReturn(t: ToolRow): boolean { return this.canManage() || t.responsableId === this.me(); }

  protected loanText(t: ToolRow): { text: string; late: boolean } | null {
    if (t.vencida && t.devolverEl) return { text: `Debía volver el ${this.day(t.devolverEl)}`, late: true };
    if (t.devolverEl) return { text: `Devolver el ${this.day(t.devolverEl)}`, late: false };
    if (t.desde) return { text: `Desde el ${this.day(t.desde)}`, late: false };
    return null;
  }

  protected toggleMenu(id: string, event: Event): void {
    event.stopPropagation();
    this.menu.set(this.menu() === id ? null : id);
  }

  protected open(d: Dialog): void {
    this.menu.set(null);
    this.error.set(null);
    this.dialog.set(d);
  }

  protected lend(t: ToolRow): void {
    const fallback = this.canManage() ? '' : (this.me() ?? '');
    this.open({ kind: 'lend', tool: t, userId: fallback, destination: 'Visit', due: todayIso(1) });
  }

  protected edit(t: ToolRow | null): void {
    this.open({ kind: 'edit', tool: t, code: t?.codigo ?? '', name: t?.nombre ?? '', category: t?.categoria ?? '', location: t?.ubicacion ?? 'Bodega',
      next: t?.proximoMantenimiento ?? '' });
  }

  protected close(): void { if (!this.busy()) this.dialog.set(null); }

  protected async submit(): Promise<void> {
    const d = this.dialog();
    if (!d) return;
    let request: Observable<unknown>;
    let message: string;
    switch (d.kind) {
      case 'lend':
        if (!d.userId) return this.error.set('Elige a quién se presta.');
        request = this.api.lend(d.tool.id, d.userId, d.destination, d.due || null);
        message = 'Herramienta prestada.';
        break;
      case 'return':
        request = this.api.giveBack(d.tool.id, d.condition, d.notes || null);
        message = 'Devolución recibida.';
        break;
      case 'maintenance-out':
        request = this.api.toMaintenance(d.tool.id, d.notes || null);
        message = 'Herramienta enviada a mantenimiento.';
        break;
      case 'maintenance-in':
        request = this.api.fromMaintenance(d.tool.id, d.next || null);
        message = 'Herramienta recibida de mantenimiento.';
        break;
      case 'retire': {
        if (!d.reason.trim()) return this.error.set('Escribe el motivo de la baja.');
        const answer = await this.confirm.confirm({
          title: 'Dar de baja la herramienta',
          message: `«${d.tool.nombre}» quedará fuera de uso. No se borra: su historial y préstamos se conservan.`,
          tone: 'danger', confirmText: 'Dar de baja',
        });
        if (answer !== 'confirm') return;
        request = this.api.retire(d.tool.id, d.reason.trim());
        message = 'Herramienta dada de baja.';
        break;
      }
      case 'edit':
        if (!d.code.trim() || !d.name.trim()) return this.error.set('Escribe el código y el nombre.');
        request = this.api.saveTool(d.tool?.id ?? null, { codigo: d.code, nombre: d.name, categoria: d.category, ubicacion: d.location || null,
          proximoMantenimiento: d.next || null });
        message = d.tool ? 'Herramienta actualizada.' : 'Herramienta agregada.';
        break;
      default:
        return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(request);
      this.toaster.show(message);
      this.dialog.set(null);
      this.state.changed();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }

  /** Para editar campos del diálogo abierto sin perder el tipo. */
  protected patch(change: Record<string, unknown>): void {
    this.dialog.update((d) => (d ? ({ ...d, ...change } as Dialog) : d));
  }
}
