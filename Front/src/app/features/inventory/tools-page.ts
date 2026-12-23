import { ResponsiveTable, MobileFilters, ListSearch } from '../../shared/responsive';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom, type Observable } from 'rxjs';
import { ApiError } from '../../api/core';
import { ToolsApi } from '../../api/inventory';
import { AuthStore } from '../../core/auth/auth-store';
import type { SaveTool, Tool, ToolStatus } from '../../interfaces/inventory';
import { ICONS } from '../../shared/icons';
import { TOOL_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import { DateField } from '../../shared/date';

interface ToolEditor {
  tool: Tool | null;
  form: SaveTool;
}

@Component({
  selector: 'nx-tools-page',
  imports: [DateField, ResponsiveTable, MobileFilters, ListSearch,
    PageHeader,
    StatusBadge,
    EmptyState,
    Loading,
    LoadError,
    Modal,
    FormsModule,
    LucideDynamicIcon,
    DatePipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tools-page.html',
  styleUrl: './tools-page.css',
})
export class ToolsPage {

  protected readonly auth = inject(AuthStore);
  private readonly api = inject(ToolsApi);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly look = TOOL_STATUS;
  protected readonly statuses = Object.keys(TOOL_STATUS) as ToolStatus[];
  protected readonly filterLabels: Record<ToolStatus, string> = {
    Available: 'Disponibles',
    Assigned: 'Asignadas',
    InField: 'En campo',
    Maintenance: 'En mantenimiento',
    Overdue: 'Vencidas',
  };
  protected readonly view = signal<'tools' | 'stock'>('tools');
  protected readonly search = signal('');
  protected readonly editor = signal<ToolEditor | null>(null);
  protected readonly deleting = signal<Tool | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly status = signal<ToolStatus | ''>('');
  protected readonly type = signal('');
  readonly mias = input<string>();
  protected readonly mine = linkedSignal(() => this.mias() === 'true');
  protected readonly selected = signal<Tool | null>(null);

  protected readonly tools = rxResource({
    params: () => ({ mine: this.mine() }),
    stream: ({ params }) => this.api.list(params),
  });
  protected readonly types = computed(() =>
    [...new Set((this.tools.hasValue() ? this.tools.value() : []).map((t) => t.type))].sort(),
  );
  protected readonly rows = computed(() =>
    (this.tools.hasValue() ? this.tools.value() : []).filter(
      (t) =>
        (!this.status() || t.status === this.status()) && (!this.type() || t.type === this.type()),
    ),
  );

  protected readonly people = rxResource({
    params: () => (this.editor() ? true : undefined),
    stream: () => this.api.people(),
  });
  protected readonly peopleOptions = computed(() => {
    const options = this.people.hasValue() ? this.people.value() : [];
    const existing = this.editor()?.tool;
    return existing?.responsibleId &&
      !options.some((person) => person.id === existing.responsibleId)
      ? [
          ...options,
          { id: existing.responsibleId, name: existing.responsibleName ?? 'Responsable actual' },
        ]
      : options;
  });
  protected readonly repairStock = rxResource({
    params: () => (this.view() === 'stock' && this.auth.can('Service') ? true : undefined),
    stream: () => this.api.repairStock(),
  });
  protected readonly repairRows = computed(() => {
    const search = this.search().trim().toLocaleLowerCase();
    const stock = this.repairStock.hasValue() ? this.repairStock.value() : [];
    return stock.filter((item) =>
      [item.code, item.name, item.category].some((text) =>
        text.toLocaleLowerCase().includes(search),
      ),
    );
  });

  protected openEditor(tool: Tool | null = null): void {
    this.error.set(null);
    const status = tool?.status ?? (this.status() || 'Available');
    this.editor.set({
      tool,
      form: {
        code: tool?.code ?? '',
        name: tool?.name ?? '',
        type: tool?.type ?? this.type(),
        status,
        location: tool?.location ?? '',
        responsibleId: tool
          ? tool.responsibleId
          : this.mine() || this.needsResponsible(status)
            ? (this.auth.user()?.id ?? null)
            : null,
        assignedFrom: tool?.assignedFrom ?? null,
        dueOn: tool?.dueOn ?? null,
      },
    });
  }

  protected needsResponsible(status: ToolStatus): boolean {
    return status === 'Assigned' || status === 'InField' || status === 'Overdue';
  }

  protected confirmDelete(tool: Tool): void {
    this.error.set(null);
    this.deleting.set(tool);
  }

  protected closeDialog(): void {
    if (this.busy()) return;
    this.editor.set(null);
    this.deleting.set(null);
  }

  protected async save(dialog: ToolEditor): Promise<void> {
    const form = dialog.form;
    await this.change(
      this.api.save(dialog.tool?.id ?? null, {
        ...form,
        assignedFrom: form.assignedFrom || null,
        dueOn: form.dueOn || null,
      }),
      dialog.tool ? 'Herramienta actualizada.' : 'Herramienta agregada.',
    );
  }

  protected async delete(tool: Tool): Promise<void> {
    await this.change(this.api.delete(tool.id), 'Herramienta eliminada.');
  }

  private async change(request: Observable<void>, message: string): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(request, { defaultValue: undefined });
      this.editor.set(null);
      this.deleting.set(null);
      this.toaster.show(message);
      this.tools.reload();
    } catch (error) {
      const detail =
        error instanceof ApiError
          ? (Object.values(error.errors).flat()[0] ?? error.message)
          : 'No se pudo guardar el cambio.';
      this.error.set(detail);
    } finally {
      this.busy.set(false);
    }
  }
}
