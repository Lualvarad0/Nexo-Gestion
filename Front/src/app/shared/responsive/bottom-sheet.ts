import { A11yModule } from '@angular/cdk/a11y';
import { Overlay, OverlayRef } from '@angular/cdk/overlay';
import { ComponentPortal } from '@angular/cdk/portal';
import { ChangeDetectionStrategy, Component, Injectable, inject, input, output } from '@angular/core';

/** Acción que se ofrece en el panel inferior. */
export interface SheetAction {
  label: string;
  disabled?: boolean;
  danger?: boolean;
  run: () => void;
}

/** Panel inferior (bottom sheet) con una lista de acciones. Atrapa el foco y se cierra con Escape. */
@Component({
  selector: 'nx-action-sheet',
  imports: [A11yModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'rt-sheet', '(keydown.escape)': 'closed.emit()' },
  template: `
    <div class="rt-sheet-panel" role="dialog" aria-modal="true" [attr.aria-label]="title()" cdkTrapFocus [cdkTrapFocusAutoCapture]="true">
      <span class="rt-sheet-grip" aria-hidden="true"></span>
      <h2 class="rt-sheet-title">{{ title() }}</h2>
      <ul class="rt-sheet-list" role="list">
        @for (a of actions(); track $index) {
          <li>
            <button type="button" class="rt-sheet-item" [class.danger]="a.danger" [disabled]="a.disabled" (click)="choose(a)">{{ a.label }}</button>
          </li>
        }
      </ul>
      <button type="button" class="rt-sheet-cancel" (click)="closed.emit()">Cancelar</button>
    </div>
  `,
})
export class ActionSheet {
  readonly title = input('Acciones');
  readonly actions = input<SheetAction[]>([]);
  readonly closed = output<void>();

  protected choose(action: SheetAction): void {
    this.closed.emit();
    // La acción corre después de cerrar para que un diálogo que abra reciba el foco.
    queueMicrotask(() => action.run());
  }
}

/** Abre el panel inferior de acciones sobre una capa de CDK Overlay. */
@Injectable({ providedIn: 'root' })
export class BottomSheet {
  private readonly overlay = inject(Overlay);
  private ref: OverlayRef | null = null;

  open(title: string, actions: SheetAction[], origin?: HTMLElement | null): void {
    this.close();
    const ref = this.overlay.create({
      hasBackdrop: true,
      backdropClass: 'cdk-overlay-dark-backdrop',
      panelClass: 'rt-sheet-pane',
      width: '100%',
      maxWidth: '100%',
      positionStrategy: this.overlay.position().global().bottom('0').centerHorizontally(),
      scrollStrategy: this.overlay.scrollStrategies.block(),
    });
    this.ref = ref;
    const componentRef = ref.attach(new ComponentPortal(ActionSheet));
    componentRef.setInput('title', title);
    componentRef.setInput('actions', actions);
    const component = componentRef.instance;
    const close = () => {
      if (this.ref !== ref) return;
      this.ref = null;
      ref.dispose();
      origin?.focus({ preventScroll: true });
    };
    component.closed.subscribe(close);
    ref.backdropClick().subscribe(close);
    ref.detachments().subscribe(() => {
      if (this.ref === ref) this.ref = null;
    });
  }

  close(): void {
    this.ref?.dispose();
    this.ref = null;
  }
}
