import { CurrencyPipe, DatePipe } from '@angular/common';
import { CdkTrapFocus } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, computed,
  effect, inject, input, linkedSignal, output, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { DirectoryApi, type DirectoryContact, type DirectoryDetail, type DirectoryEvent } from '../../api/customers/directory-api';
import { SidebarData } from '../../layout/company/sidebar/sidebar-data';
import { ICONS } from '../../shared/icons';
import { SERVICE_STATUS } from '../../shared/labels';
import { apiMessage, avatarTone, daysSince, initials, ORDER_TONES, telephone, whatsapp } from './directory-lookups';

export type DirectoryEdit = 'nombre' | 'telefono' | 'correo' | 'direccion' | 'all';
const LABELS: Record<Exclude<DirectoryEdit, 'all'>, string> = {
  nombre: 'Nombre', telefono: 'Teléfono', correo: 'Correo', direccion: 'Dirección',
};

@Component({
  selector: 'nx-customer-drawer',
  imports: [CdkTrapFocus, FormsModule, RouterLink, LucideDynamicIcon, CurrencyPipe, DatePipe],
  templateUrl: './customer-drawer.html',
  styleUrls: ['./directory-presentation.css', './customer-drawer.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CustomerDrawer {
  private readonly api = inject(DirectoryApi);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly id = input.required<string>();
  readonly canEdit = input(false);
  readonly canCreateOrder = input(false);
  readonly edit = input<DirectoryEdit | null>(null);
  readonly showOrders = input(false);
  readonly closed = output<void>();
  readonly changed = output<void>();
  protected readonly icons = ICONS;
  protected readonly statuses = SERVICE_STATUS;
  protected readonly tones = ORDER_TONES;
  protected readonly labels = LABELS;
  protected readonly contactFields = ['telefono', 'correo', 'direccion'] as const;
  protected readonly initials = initials;
  protected readonly avatarTone = avatarTone;
  protected readonly whatsapp = whatsapp;
  protected readonly tel = telephone;
  protected readonly daysSince = daysSince;
  protected readonly error = signal('');
  protected readonly busy = signal(false);
  protected readonly editing = linkedSignal(() => this.edit());
  protected readonly form = signal<DirectoryContact>({ nombre: '', telefono: '', correo: '', direccion: '' });
  protected readonly extended = linkedSignal(() => this.showOrders());
  protected readonly detail = rxResource({ params: () => this.id(), stream: ({ params }) => this.api.detail(params) });
  protected readonly history = rxResource({
    params: () => ({ id: this.id(), limit: this.extended() ? 0 : 5 }),
    stream: ({ params }) => this.api.history(params.id, params.limit),
  });
  protected readonly fields = computed(() => {
    const field = this.editing();
    return field === 'all' ? ['nombre', 'telefono', 'correo', 'direccion'] as const : field ? [field] : [];
  });
  protected readonly notes = signal('');
  protected readonly noteState = signal<'idle' | 'pending' | 'saving' | 'saved' | 'error'>('idle');
  protected readonly noteError = signal('');
  private savedNotes = '';
  private noteOwner = '';
  private timer: ReturnType<typeof setTimeout> | undefined;
  private saving: Promise<void> | null = null;

  constructor() {
    const recent = inject(SidebarData);
    inject(DestroyRef).onDestroy(() => {
      clearTimeout(this.timer);
      if (this.noteState() === 'pending' || this.noteState() === 'saving') void this.saveNotes();
    });
    effect(() => {
      if (!this.detail.hasValue()) return;
      const customer = this.detail.value();
      if (this.noteOwner !== customer.id) {
        clearTimeout(this.timer);
        this.noteOwner = customer.id;
        this.savedNotes = customer.notas;
        this.notes.set(customer.notas);
        this.noteState.set('idle');
        this.noteError.set('');
      }
      untracked(() => recent.remember({ route: '/app/clientes-servicio/' + customer.id, label: customer.nombre }));
    });
    effect(() => {
      if (!this.editing() || !this.detail.hasValue() || !this.canEdit()) return;
      this.fill(this.detail.value());
      this.focusEdit();
    });
  }

  protected dismiss(): void {
    if (this.noteState() === 'pending' || this.noteState() === 'saving') void this.saveNotes();
    this.closed.emit();
  }

  protected openEditor(field: DirectoryEdit): void {
    this.error.set('');
    this.editing.set(field);
  }

  protected update(field: keyof DirectoryContact, value: string): void {
    this.form.update(form => ({ ...form, [field]: value }));
  }

  protected async saveContact(): Promise<void> {
    if (this.busy() || !this.editing() || !this.canEdit()) return;
    this.busy.set(true);
    this.error.set('');
    const values = this.form();
    const patch = Object.fromEntries(this.fields().map(key => [key, values[key].trim()]));
    try {
      await firstValueFrom(this.api.edit(this.id(), patch));
      this.editing.set(null);
      this.detail.reload();
      this.changed.emit();
    } catch (error) {
      this.error.set(apiMessage(error, 'No se pudo guardar el contacto.'));
    } finally { this.busy.set(false); }
  }

  protected noteChanged(value: string): void {
    this.notes.set(value);
    this.noteState.set('pending');
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.saveNotes(), 800);
  }

  protected async saveNotes(): Promise<void> {
    clearTimeout(this.timer);
    if (!this.canEdit()) return;
    if (this.saving) {
      await this.saving;
      if (this.noteState() !== 'error' && this.notes() !== this.savedNotes) await this.saveNotes();
      return;
    }
    const id = this.noteOwner;
    const value = this.notes();
    if (!id || id !== this.id()) return;
    if (value === this.savedNotes) {
      this.noteState.set('saved');
      return;
    }
    this.noteState.set('saving');
    this.saving = firstValueFrom(this.api.notes(id, value, this.savedNotes)).then(() => {
      if (this.noteOwner !== id) return;
      this.savedNotes = value;
      this.noteState.set(this.notes() === value ? 'saved' : 'pending');
      this.noteError.set('');
    }).catch((error: unknown) => {
      if (this.noteOwner !== id) return;
      this.noteState.set('error');
      this.noteError.set(apiMessage(error, 'No se pudo guardar la nota.'));
    }).finally(() => { this.saving = null; });
    await this.saving;
  }

  protected eventTitle(event: DirectoryEvent): string {
    if (event.tipo === 'cliente') return 'Cliente registrado';
    if (event.tipo === 'orden') return 'Orden creada';
    if (event.tipo === 'entrega') return 'Equipo entregado';
    return event.estado ? this.statuses[event.estado].label : 'Estado actualizado';
  }

  protected eventTone(event: DirectoryEvent): string {
    return event.tipo === 'cliente' ? 'green' : event.tipo === 'orden' ? 'blue' : event.estado ? this.tones[event.estado] : 'violet';
  }

  private fill(customer: DirectoryDetail): void {
    this.form.set({ nombre: customer.nombre, telefono: customer.telefono ?? '', correo: customer.correo ?? '',
      direccion: customer.direccion ?? '' });
  }

  private focusEdit(): void {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('[data-contact-editor] input')?.focus(),
      { injector: this.injector });
  }
}

