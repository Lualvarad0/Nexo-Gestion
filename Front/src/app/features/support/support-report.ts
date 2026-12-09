import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { COMPANY_NAV } from '../../core/navigation';
import { ICONS } from '../../shared/icons';
import { Modal } from '../../shared/modal';
import { SupportApi, type TicketPriority, type TicketType } from './support-api';
import { SupportFiles } from './support-files';
import { SupportUpload } from './support-upload';

export const SUPPORT_MODULES = [
  ...new Map(COMPANY_NAV.map((module) => [module.path, module.label])),
  ['soporte', 'Soporte'], ['general', 'General'],
] as const;

export function reportedRoute(value: string | undefined): string {
  if (!value) return '';
  const path = value.startsWith('/') ? value : '/' + value;
  return /^\/app\/[a-z0-9-]+(?:\/[a-z0-9-]+)*$/i.test(path) ? path : '';
}

@Component({
  selector: 'nx-support-report',
  imports: [Modal, FormsModule, LucideDynamicIcon, SupportUpload],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './support-report.html',
  styleUrl: './support-report.css',
})
export class SupportReport implements OnInit {
  private readonly api = inject(SupportApi);
  readonly origin = input('');
  readonly initialSubject = input('');
  readonly initialType = input<TicketType>('Error');
  readonly closed = output<void>();
  readonly created = output<string>();
  protected readonly icons = ICONS;
  protected readonly modules = SUPPORT_MODULES;
  protected readonly types = [
    { value: 'Error', label: 'Error del sistema', icon: ICONS.error },
    { value: 'Sugerencia', label: 'Sugerencia', icon: ICONS.plus },
    { value: 'Consulta', label: 'Consulta', icon: ICONS.help },
  ] as const;
  protected readonly files = new SupportFiles();
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly submitted = signal(false);
  protected readonly form = {
    tipo: 'Error' as TicketType, modulo: 'general', prioridad: 'Media' as TicketPriority,
    asunto: '', contenido: '', technical: true,
  };

  constructor() { inject(DestroyRef).onDestroy(() => this.files.clear()); }

  ngOnInit(): void {
    this.form.asunto = this.initialSubject().slice(0, 180);
    this.form.tipo = this.initialType();
    const module = reportedRoute(this.origin()).split('/')[2];
    if (this.modules.some(([path]) => path === module)) this.form.modulo = module;
  }

  protected paste(event: ClipboardEvent): void { this.files.add(event.clipboardData?.files ?? null); }
  protected drop(event: DragEvent): void { event.preventDefault(); this.files.add(event.dataTransfer?.files ?? null); }

  protected async submit(): Promise<void> {
    if (this.busy()) return;
    this.submitted.set(true);
    if (this.form.asunto.trim().length < 4 || this.form.contenido.trim().length < 15) return;
    this.busy.set(true);
    this.error.set('');
    const body = new FormData();
    for (const key of ['tipo', 'modulo', 'prioridad', 'asunto', 'contenido'] as const) body.set(key, this.form[key].trim());
    if (this.form.technical) {
      body.set('datosTecnicos', JSON.stringify({
        ruta: reportedRoute(this.origin()),
        navegador: navigator.userAgent,
        sistema: navigator.platform,
        resolucion: `${screen.width} × ${screen.height}`,
        version: Array.from(document.scripts).map((script) => script.getAttribute('src') ?? '')
          .find((src) => /^main-[a-z0-9]+\.js$/i.test(src))?.slice(5, -3) ?? 'Desarrollo',
        fecha: new Date().toISOString(),
      }));
    }
    this.files.append(body);
    try {
      const ticket = await firstValueFrom(this.api.create(body));
      this.created.emit(ticket.id);
    } catch (error) {
      const detail = error instanceof HttpErrorResponse ? error.error?.detail : null;
      this.error.set(detail || 'No se pudo enviar el reporte. Intenta de nuevo.');
    } finally {
      this.busy.set(false);
    }
  }
}

