import { CdkDrag, CdkDragHandle, CdkDropList, type CdkDragDrop } from '@angular/cdk/drag-drop';
import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, Directive, ElementRef, Injector, TemplateRef, afterNextRender, computed, contentChildren, inject, input } from '@angular/core';
import {
  LucideArrowLeft, LucideArrowRight, LucideCheck, LucideDynamicIcon, LucideEyeOff, LucideGripVertical, LucideMove, LucidePlus, LucideRotateCcw,
} from '@lucide/angular';
import type { BoardState } from './board-state';

/** Contenido de un bloque: `<ng-template nxBoardBlock="kpi">`. */
@Directive({ selector: 'ng-template[nxBoardBlock]' })
export class BoardBlockTemplate {
  readonly id = input.required<string>({ alias: 'nxBoardBlock' });
  readonly template = inject<TemplateRef<unknown>>(TemplateRef);
}

/** Rejilla de bloques que cada usuario ordena, ensancha y oculta. La usan el panel de plataforma y la auditoría. */
@Component({
  selector: 'nx-board',
  imports: [CdkDropList, CdkDrag, CdkDragHandle, LucideDynamicIcon, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './board.css',
  template: `
    @if (board().editing()) {
      <section class="edbar" aria-label="Personalizar el tablero"><svg [lucideIcon]="icons.move" aria-hidden="true"></svg>
        <div>Arrastra los bloques para ordenarlos<span class="wide">, cambia su ancho</span> u ocúltalos<small>Se guarda solo para tu usuario, en este y en otros dispositivos</small></div>
        <button type="button" [disabled]="board().restoring()" (click)="board().restore()"><svg [lucideIcon]="icons.restore" aria-hidden="true"></svg>Restaurar</button>
        <button type="button" class="p" (click)="board().finish()"><svg [lucideIcon]="icons.check" aria-hidden="true"></svg>Listo</button></section>
      <section class="tray" aria-label="Bloques ocultos"><span>{{ board().hidden().length ? 'Bloques ocultos:' : 'No hay bloques ocultos' }}</span>
        @for (id of board().hidden(); track id) { <button type="button" (click)="board().add(id)"><svg [lucideIcon]="icons.add" aria-hidden="true"></svg>{{ board().blocks[id].title }}</button> }</section>
    }
    <section class="grid" [class.editing]="board().editing()" [attr.aria-busy]="busy()" cdkDropList cdkDropListOrientation="mixed" [cdkDropListDisabled]="!board().editing()" (cdkDropListDropped)="drop($event)">
      @for (id of board().order(); track id) {
        <article class="w" [class.bare]="board().blocks[id].bare" [class.wide]="board().width(id) >= 8" [class.fill]="id === alone()" [attr.aria-label]="board().blocks[id].title" [id]="'bloque-' + id" [style.--c]="board().width(id)" cdkDrag cdkDragPreviewContainer="parent" [cdkDragDisabled]="!board().editing()">
          @if (board().editing()) {
            <div class="tbx" role="toolbar" [attr.aria-label]="'Ajustar ' + board().blocks[id].title">
              <button type="button" class="grip" cdkDragHandle aria-hidden="true" tabindex="-1"><svg [lucideIcon]="icons.grip"></svg></button>
              <button type="button" aria-label="Mover antes" [disabled]="$first" (click)="move($index, -1, $event)"><svg [lucideIcon]="icons.before" aria-hidden="true"></svg></button>
              <button type="button" aria-label="Mover después" [disabled]="$last" (click)="move($index, 1, $event)"><svg [lucideIcon]="icons.after" aria-hidden="true"></svg></button>
              @if (board().blocks[id].widths.length > 1) {
                @for (w of board().blocks[id].widths; track w) { <button type="button" class="sz" [class.on]="board().width(id) === w" [attr.aria-pressed]="board().width(id) === w" [attr.aria-label]="'Ancho ' + sizes[w]" (click)="board().resize(id, w)">{{ sizes[w] }}</button> }
              }
              <button type="button" [attr.aria-label]="'Ocultar ' + board().blocks[id].title" (click)="board().hide(id)"><svg [lucideIcon]="icons.hide" aria-hidden="true"></svg></button>
            </div>
          }
          <div class="content" [attr.inert]="board().editing() ? '' : null"><ng-container [ngTemplateOutlet]="templates().get(id) ?? null" /></div>
        </article>
      }
    </section>
  `,
})
export class Board {
  readonly board = input.required<BoardState>();
  readonly busy = input(false);
  private readonly blocks = contentChildren(BoardBlockTemplate);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly templates = computed(() => new Map(this.blocks().map((b) => [b.id(), b.template])));
  /** En dos columnas los bloques angostos van en pareja; si son impares, el último ocupa la fila entera. */
  protected readonly alone = computed(() => { const narrow = this.board().order().filter((id) => this.board().width(id) < 8); return narrow.length % 2 ? narrow[narrow.length - 1] : null; });
  protected readonly sizes: Record<number, string> = { 4: 'S', 6: 'M', 8: 'L', 12: 'XL' };
  protected readonly icons = {
    move: LucideMove.icon, grip: LucideGripVertical.icon, hide: LucideEyeOff.icon, add: LucidePlus.icon, restore: LucideRotateCcw.icon,
    check: LucideCheck.icon, before: LucideArrowLeft.icon, after: LucideArrowRight.icon,
  };

  protected drop(event: CdkDragDrop<unknown>): void { this.board().move(event.previousIndex, event.currentIndex); }

  /** Con teclado, el foco sigue en el bloque que se movió. */
  protected move(index: number, step: 1 | -1, event: Event): void {
    const block = (event.currentTarget as HTMLElement).closest('article')?.id;
    const label = (event.currentTarget as HTMLElement).getAttribute('aria-label');
    this.board().move(index, index + step);
    afterNextRender(() => {
      const buttons = [...this.host.nativeElement.querySelectorAll<HTMLButtonElement>(`#${block} .tbx button:not(.grip):not(:disabled)`)];
      (buttons.find((b) => b.getAttribute('aria-label') === label) ?? buttons[0])?.focus();
    }, { injector: this.injector });
  }
}
