import { DIALOG_DATA, Dialog, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, Injectable, ViewEncapsulation, inject } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { firstValueFrom } from 'rxjs';
import { ICONS } from './icons';

export type ConfirmResult = 'confirm' | 'secondary' | 'cancel';
type DialogTone = 'warning' | 'danger' | 'info' | 'success';

interface DialogMessage {
  title: string;
  message: string;
  tone: DialogTone;
  icon?: string;
}

export interface ConfirmDialogOptions extends DialogMessage {
  confirmText: string;
  cancelText?: string;
  secondaryText?: string;
  confirmTone?: DialogTone;
}

interface DialogData extends ConfirmDialogOptions {
  id: string;
  acknowledge: boolean;
}

const tones = {
  warning: { token: 'amber', icon: ICONS.warning },
  danger: { token: 'red', icon: ICONS.error },
  info: { token: 'blue', icon: ICONS.info },
  success: { token: 'green', icon: ICONS.ok },
} as const;

@Component({
  selector: 'nx-confirm-dialog',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './confirm-dialog.html',
  // Los estilos incluyen el panel y el fondo que CDK monta fuera del componente.
  encapsulation: ViewEncapsulation.None,
  styleUrl: './confirm-dialog.css',
})
export class ConfirmDialogComponent {
  protected readonly data = inject<DialogData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<ConfirmResult>>(DialogRef);
  protected readonly tone = tones[this.data.tone];
  protected readonly actionTone = tones[this.data.confirmTone ?? this.data.tone].token;
  protected readonly icon = this.data.icon && Object.hasOwn(ICONS, this.data.icon)
    ? ICONS[this.data.icon as keyof typeof ICONS] : this.tone.icon;
}

@Injectable({ providedIn: 'root' })
export class ConfirmDialogService {
  private readonly dialog = inject(Dialog);
  private nextId = 0;

  confirm(opts: ConfirmDialogOptions): Promise<ConfirmResult> {
    return this.open(opts, false);
  }

  async alert(opts: DialogMessage): Promise<void> {
    await this.open({ ...opts, confirmText: 'Entendido' }, true);
  }

  private async open(opts: ConfirmDialogOptions, acknowledge: boolean): Promise<ConfirmResult> {
    const id = `nx-confirm-dialog-${++this.nextId}`;
    const ref = this.dialog.open<ConfirmResult, DialogData>(ConfirmDialogComponent, {
      id,
      data: { ...opts, id, acknowledge },
      role: 'alertdialog',
      ariaModal: true,
      ariaLabelledBy: id + '-title',
      ariaDescribedBy: id + '-message',
      autoFocus: '[data-dialog-initial-focus]',
      restoreFocus: true,
      panelClass: 'nx-confirm-dialog-panel',
      backdropClass: 'nx-confirm-dialog-backdrop',
    });
    return (await firstValueFrom(ref.closed, { defaultValue: undefined })) ?? 'cancel';
  }
}
