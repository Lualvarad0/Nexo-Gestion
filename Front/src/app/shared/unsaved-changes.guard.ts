import { Injector, inject } from '@angular/core';
import type { CanDeactivateFn } from '@angular/router';
import type { ConfirmDialogOptions } from './confirm-dialog';

export interface HasUnsavedChanges {
  hasUnsavedChanges(): boolean;
  saveDraft?(): Promise<void>;
  discardDraft?(): void;
}

export function confirmUnsavedChanges(options: ConfirmDialogOptions): CanDeactivateFn<HasUnsavedChanges> {
  return async component => {
    if (!component.hasUnsavedChanges()) return true;
    const injector = inject(Injector);
    const { ConfirmDialogService } = await import('./confirm-dialog');
    const dialogs = injector.get(ConfirmDialogService);
    const result = await dialogs.confirm({ ...options, secondaryText: component.saveDraft ? options.secondaryText : undefined });
    if (result === 'confirm') {
      component.discardDraft?.();
      return true;
    }
    if (result !== 'secondary' || !component.saveDraft) return false;
    try {
      await component.saveDraft();
      return true;
    } catch {
      await dialogs.alert({
        title: 'No se pudo guardar el borrador',
        message: 'Tus datos siguen en el formulario. Puedes volver a intentar guardar el borrador o seguir editando.',
        tone: 'danger',
      });
      return false;
    }
  };
}
