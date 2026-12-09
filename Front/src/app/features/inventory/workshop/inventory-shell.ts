import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import {
  LucideBackpack, LucideBoxes, LucideHammer, LucidePackagePlus, LucidePlus, LucideRotateCcwClock, LucideWrench,
} from '@lucide/angular';
import { LucideDynamicIcon } from '@lucide/angular';
import { ArticleEditorDialog } from './article-editor-dialog';
import { EntryDialog } from './entry-dialog';
import { InventoryState } from './inventory-state';

/** Pantalla Inventario: encabezado, pestañas (en la URL) y diálogos de entrada y artículo. */
@Component({
  selector: 'nx-inventory-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, LucideDynamicIcon, EntryDialog, ArticleEditorDialog],
  providers: [InventoryState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './workshop.css',
  template: `
    <header class="inv-head">
      <div class="inv-title">
        <span class="tile" data-tone="teal"><svg [lucideIcon]="icons.boxes" aria-hidden="true"></svg></span>
        <div>
          <h1>Inventario</h1>
          <p>Repuestos, insumos y herramientas del taller</p>
        </div>
      </div>
      @if (state.canManage()) {
        <div class="inv-actions">
          <button type="button" class="btn btn-secondary" (click)="state.entryFor.set({ articuloId: null })">
            <svg [lucideIcon]="icons.entry" aria-hidden="true"></svg> Registrar entrada
          </button>
          <button type="button" class="btn btn-soft" (click)="state.editorFor.set({ articuloId: null })">
            <svg [lucideIcon]="icons.plus" aria-hidden="true"></svg> Nuevo artículo
          </button>
        </div>
      }
    </header>

    @if (state.permissions()) {
      <p class="small muted mb-3">
        @if (state.canManage()) {
          Crea el repuesto o insumo en «Nuevo artículo» y luego registra la cantidad y la ubicación en «Registrar entrada».
          Para productos de venta, abre el <a routerLink="/app/inventario/catalogo">Catálogo de productos</a>.
        } @else {
          Puedes consultar el inventario. La carga de artículos y existencias está a cargo del administrador o del personal con permiso para gestionar Inventario.
        }
      </p>
    }

    <nav class="inv-tabs" aria-label="Secciones de inventario">
      <div role="tablist" aria-label="Secciones de inventario" style="display: contents">
        @for (tab of tabs(); track tab.path) {
          <a role="tab" [routerLink]="tab.path" routerLinkActive="on" #rla="routerLinkActive"
            [attr.aria-selected]="rla.isActive" [attr.aria-current]="rla.isActive ? 'page' : null">
            <svg [lucideIcon]="tab.icon" aria-hidden="true"></svg> {{ tab.label }}
            @if (tab.badge) {
              <span class="tab-count" [attr.data-tone]="tab.badge.tone">{{ tab.badge.text }}</span>
            }
          </a>
        }
      </div>
    </nav>

    <router-outlet />

    @if (state.entryFor(); as entry) {
      <nx-entry-dialog [articleId]="entry.articuloId" (closed)="state.entryFor.set(null)" (saved)="state.changed()" />
    }
    @if (state.editorFor(); as editor) {
      <nx-article-editor [articleId]="editor.articuloId" (closed)="state.editorFor.set(null)" (saved)="state.changed()" />
    }
  `,
})
export class InventoryShell {
  protected readonly state = inject(InventoryState);
  protected readonly icons = {
    boxes: LucideBoxes.icon,
    entry: LucidePackagePlus.icon,
    plus: LucidePlus.icon,
  };

  protected readonly tabs = computed(() => {
    const s = this.state.summary.hasValue() ? this.state.summary.value() : null;
    const tabs: { path: string; label: string; icon: typeof LucideWrench.icon; badge: { text: string; tone: string } | null }[] = [
      { path: 'repuestos', label: 'Repuestos e insumos', icon: LucideWrench.icon, badge: null },
      {
        path: 'herramientas',
        label: 'Herramientas',
        icon: LucideHammer.icon,
        badge: s?.herramientasVencidas ? { text: `${s.herramientasVencidas} ${s.herramientasVencidas === 1 ? 'vencida' : 'vencidas'}`, tone: 'red' } : null,
      },
    ];
    if (s?.permisos.miKitId || s?.permisos.gestionar)
      tabs.push({
        path: 'mi-kit',
        label: s?.permisos.miKitId ? 'Mi kit' : 'Kits',
        icon: LucideBackpack.icon,
        badge: s?.kitReponer ? { text: `reponer ${s.kitReponer}`, tone: 'amber' } : null,
      });
    tabs.push({ path: 'movimientos', label: 'Movimientos', icon: LucideRotateCcwClock.icon, badge: null });
    return tabs;
  });

}
