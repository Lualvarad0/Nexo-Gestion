import { DatePipe, NgComponentOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, afterRenderEffect, computed, effect, inject, input, resource, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  LucideArrowLeftRight, LucideChevronRight, LucideCloud, LucideDynamicIcon, LucideMonitorCheck, LucideSearch, LucideSettings, LucideSquareTerminal, LucideTriangleExclamationPoint,
} from '@lucide/angular';
import type { ApiError } from '../../../api/core';
import { Modal } from '../../../shared/modal';
import { PasswordInput } from '../../../shared/password-input';
import { Toaster } from '../../../shared/toaster';
import type { HasUnsavedChanges } from '../../../shared/unsaved-changes.guard';
import { PLACES, SECTIONS, SettingsApi, grouped, search, type Place, type SectionInfo, type Slug } from './settings-data';
import { SettingsStore } from './settings-store';
import { VIEWS } from './settings-views';

/** Configuración de la plataforma: portada con los apartados y la página de cada uno. */
@Component({
  selector: 'nx-platform-settings',
  imports: [DatePipe, FormsModule, LucideDynamicIcon, Modal, NgComponentOutlet, PasswordInput, RouterLink],
  providers: [SettingsStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../audit/audit-base.css', './settings.css', './settings-page.css'],
  templateUrl: './settings-page.html',
  host: { '(window:beforeunload)': 'warnUnload($event)', '(window:resize)': 'revealChosen()' },
})
export class PlatformSettingsPage implements HasUnsavedChanges {
  private readonly api = inject(SettingsApi);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly store = inject(SettingsStore);

  /** De la dirección: /plataforma/configuracion/{apartado}. */
  readonly apartado = input<Slug>();

  protected readonly icons = { settings: LucideSettings.icon, search: LucideSearch.icon, next: LucideChevronRight.icon, warning: LucideTriangleExclamationPoint.icon };
  protected readonly places = Object.entries(PLACES) as [Place, string][];
  protected readonly placeName = PLACES;
  protected readonly placeIcon = { nexo: LucideMonitorCheck.icon, both: LucideArrowLeftRight.icon, server: LucideSquareTerminal.icon, aws: LucideCloud.icon };
  protected readonly all = grouped(SECTIONS);

  protected readonly query = signal('');
  protected readonly groups = computed(() => grouped(search(SECTIONS, this.query())));
  protected readonly current = computed<SectionInfo | undefined>(() => SECTIONS.find((s) => s.slug === this.apartado()));
  protected readonly view = resource({ params: () => this.current()?.slug, loader: ({ params }) => VIEWS[params]() });

  private readonly noticeList = rxResource({ params: () => ({ section: this.apartado(), saves: this.store.saves() }), stream: () => this.api.notices() });
  private readonly lastNotices = signal<Record<string, string>>({});
  protected readonly notices = this.lastNotices.asReadonly();

  protected readonly asking = signal(false);
  protected readonly password = signal('');
  protected readonly busy = signal(false);
  protected readonly passwordError = signal('');

  constructor() {
    effect(() => this.store.section.set(this.current()?.key));
    effect(() => { if (this.noticeList.hasValue()) this.lastNotices.set(Object.fromEntries(this.noticeList.value().map((n) => [n.section, n.text]))); });
    effect(() => { if (this.current()) untracked(() => this.query.set('')); });
    afterRenderEffect(() => { if (this.current()) this.revealChosen(); });
  }

  /** En el móvil el menú de apartados se desliza: el elegido queda siempre a la vista. */
  protected revealChosen(): void {
    const menu = this.host.nativeElement.querySelector<HTMLElement>('.menu');
    const chosen = menu?.querySelector<HTMLElement>('.on');
    if (menu && chosen) menu.scrollLeft += chosen.getBoundingClientRect().left - menu.getBoundingClientRect().left - (menu.clientWidth - chosen.offsetWidth) / 2;
  }

  hasUnsavedChanges(): boolean { return this.store.changes() > 0; }
  discardDraft(): void { this.store.discard(); }

  protected warnUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) event.preventDefault();
  }

  protected notice(section: SectionInfo): string | undefined {
    return this.notices()[section.key ?? section.slug];
  }

  /** Buscar desde un apartado lleva a la portada, que es la que se filtra. */
  protected async find(text: string, box: HTMLInputElement): Promise<void> {
    if (text && this.current() && !(await this.router.navigateByUrl('/plataforma/configuracion'))) { box.value = ''; return; }
    this.query.set(text);
    box.focus();
  }

  protected ask(): void {
    this.password.set('');
    this.passwordError.set('');
    this.asking.set(true);
  }

  protected async save(): Promise<void> {
    if (this.busy() || !this.password()) return;
    this.busy.set(true);
    this.passwordError.set('');
    try {
      await this.store.save(this.password());
      this.asking.set(false);
      this.toaster.show('Configuración guardada · queda en Auditoría');
    } catch (e) {
      const error = e as ApiError;
      if (error.field?.('password')) {
        this.passwordError.set(error.field('password')!);
        // El botón se desactiva mientras guarda y pierde el foco: sin esto, Escape dejaría de cerrar.
        this.host.nativeElement.querySelector<HTMLElement>('#settings-password')?.focus();
        return;
      }
      this.asking.set(false);
      this.toaster.show(error.message, 'err');
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid=true]')?.focus());
    } finally {
      this.password.set('');
      this.busy.set(false);
    }
  }
}
