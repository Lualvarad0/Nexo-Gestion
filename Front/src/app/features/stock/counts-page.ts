import { ResponsiveTable } from '../../shared/responsive';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom, of } from 'rxjs';
import { ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ICONS } from '../../shared/icons';
import { COUNT_STATUS } from '../../shared/labels';
import { Modal } from '../../shared/modal';
import { EmptyState, Kpi, LoadError, Loading, PageHeader, StatusBadge, Toaster } from '../../shared/ui';
import type { CountLine } from '../../interfaces/stock';
import { StockApi } from '../../api/stock';
import { DateField } from '../../shared/date';

/** Toma física: conteo por ubicación, explicación de diferencias, revisión y aprobación de ajustes. */
@Component({
  selector: 'nx-counts-page',
  imports: [DateField, ResponsiveTable, PageHeader, Kpi, StatusBadge, EmptyState, Loading, LoadError, Modal, FormsModule, LucideDynamicIcon, DatePipe, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './counts-page.html',
})
export class CountsPage {
  protected readonly auth = inject(AuthStore);
  readonly focused = input(false);
  private readonly api = inject(StockApi);
  private readonly toaster = inject(Toaster);
  private readonly router = inject(Router);
  protected readonly icons = ICONS;
  protected readonly look = COUNT_STATUS;

  protected readonly counts = rxResource({ stream: () => this.api.counts() });
  protected readonly selectedId = linkedSignal(() => this.counts.value()?.find(c => c.status !== 'Approved' && c.status !== 'Cancelled')?.id ?? null);
  protected readonly count = rxResource({
    params: () => this.selectedId(),
    stream: ({ params }) => (params ? this.api.count(params) : of(null)),
  });
  /** Copia editable de las líneas; se reinicia cuando llega la toma del servidor. */
  protected readonly lines = linkedSignal<CountLine[]>(() => (this.count.value()?.lines ?? []).map((l) => ({ ...l })));
  protected readonly restricted = computed(() => this.auth.session()?.countOnly === true);
  protected readonly canCreate = computed(() => !this.restricted() && this.auth.can('Inventory', 'Create'));
  protected readonly canSchedule = computed(() => this.canCreate() && this.auth.can('Inventory', 'Approve'));
  protected readonly options = rxResource({ params: () => this.canCreate() ? true : undefined, stream: () => this.api.options() });

  protected readonly editable = computed(() => this.count.value()?.status === 'Counting' && (this.restricted() || this.auth.can('Inventory', 'Edit')));
  protected readonly counted = computed(() => this.lines().filter((l) => l.counted !== null).length);
  protected readonly differences = computed(() => this.lines().filter((l) => l.counted !== null && l.expected !== null && l.counted !== l.expected));
  protected readonly missing = computed(() => this.differences().reduce((a, l) => a + Math.max(0, (l.expected ?? 0) - (l.counted ?? 0)), 0));
  protected readonly diffValue = computed(() => this.differences().reduce((a, l) => a + ((l.counted ?? 0) - (l.expected ?? 0)) * l.cost, 0));
  protected readonly others = computed(() => (this.counts.value() ?? []).filter((c) => c.id !== this.selectedId()));

  protected readonly busy = signal(false);
  protected readonly creating = signal(false);
  protected readonly approving = signal(false);
  protected readonly cancelling = signal(false);
  protected reason = '';
  protected form = { locationId: '', counterUserId: '', blind: true, scheduledFor: '' };
  protected readonly today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Guayaquil' }).format(new Date());

  protected async signOut(): Promise<void> {
    await this.auth.logout();
    await this.router.navigateByUrl('/ingresar', { replaceUrl: true });
  }

  protected downloadEvidence(): void {
    const count = this.count.value();
    if (count?.status !== 'Approved' || this.restricted()) return;
    const rows = [
      ['Código de toma', count.code],
      ['Empresa', this.auth.workspace()?.name ?? ''],
      ['Sucursal', count.branchName],
      ['Ubicación', count.locationName],
      ['Fecha programada', count.scheduledFor ?? ''],
      ['Inicio', count.startedAt],
      ['Responsable del conteo', count.counter],
      ['Enviado a revisión', count.reviewedAt ?? ''],
      ['Aprobado por', count.approvedBy ?? ''],
      ['Fecha de aprobación', count.approvedAt ?? ''],
      [],
      ['Código', 'Producto', 'Registrado', 'Contado', 'Diferencia', 'Justificación'],
      ...count.lines.map(line => [line.code, line.name, line.expected, line.counted, line.difference, line.explanation]),
    ];
    const encode = (cell: string | number | null): string => {
      const value = cell ?? '';
      const safe = typeof value === 'string' && /^[\s]*[=+@-]/.test(value) ? "'" + value : String(value);
      return '"' + safe.replaceAll('"', '""') + '"';
    };
    const url = URL.createObjectURL(new Blob(['\uFEFF', rows.map(row => row.map(encode).join(',')).join('\r\n')], { type: 'text/csv;charset=utf-8' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = count.code + '-evidencia.csv';
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  protected async begin(): Promise<void> {
    const id = this.selectedId();
    if (id && await this.run(() => this.api.beginCount(id), 'Conteo iniciado.')) this.counts.reload();
  }

  protected async cancel(): Promise<void> {
    const id = this.selectedId();
    if (!id || this.reason.trim().length < 8) return;
    if (await this.run(() => this.api.cancelCount(id, this.reason.trim()), 'Conteo cancelado.')) {
      this.cancelling.set(false);
      this.counts.reload();
    }
  }

  protected setCounted(line: CountLine, value: string | number | null): void {
    const counted = value === '' || value === null ? null : Math.max(0, Number(value));
    this.lines.update((ls) => ls.map((l) => (l.productId === line.productId ? { ...l, counted, difference: counted === null || l.expected === null ? null : counted - l.expected } : l)));
  }

  protected setExplanation(line: CountLine, explanation: string): void {
    this.lines.update((ls) => ls.map((l) => (l.productId === line.productId ? { ...l, explanation } : l)));
  }

  protected async save(silent = false): Promise<boolean> {
    const id = this.selectedId();
    if (!id) return false;
    return this.run(
      () => this.api.saveCountLines(id, this.lines().map((l) => ({ productId: l.productId, counted: l.counted, explanation: l.explanation || null }))),
      silent ? null : 'Conteo guardado.',
    );
  }

  protected async submit(): Promise<void> {
    if (!(await this.save(true))) return;
    if (await this.run(() => this.api.submitCount(this.selectedId()!), 'Toma enviada a revisión del supervisor.')) this.counts.reload();
  }

  protected async approve(): Promise<void> {
    if (await this.run(() => this.api.approveCount(this.selectedId()!), 'Ajustes aprobados y stock actualizado.')) {
      this.approving.set(false);
      this.counts.reload();
    }
  }

  protected async start(): Promise<void> {
    const opt = this.options.value();
    const body = {
      locationId: this.form.locationId || opt?.locations[0]?.id || '',
      counterUserId: this.form.counterUserId || this.auth.user()?.id || '',
      blind: this.form.blind,
      scheduledFor: this.canSchedule() ? this.form.scheduledFor || null : null,
    };
    this.busy.set(true);
    try {
      const id = await firstValueFrom(this.api.startCount(body));
      this.creating.set(false);
      this.counts.reload();
      this.selectedId.set(id);
      this.toaster.show(body.scheduledFor ? 'Conteo programado. Se generó el aviso por correo.' : 'Sesión de conteo creada.');
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }

  private async run(call: () => ReturnType<StockApi['submitCount']>, success: string | null): Promise<boolean> {
    this.busy.set(true);
    try {
      await firstValueFrom(call(), { defaultValue: undefined });
      if (success) this.toaster.show(success);
      this.count.reload();
      return true;
    } catch (e) {
      this.toaster.show((e as ApiError).message, 'err');
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
