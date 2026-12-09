import type { CanDeactivateFn, Routes } from '@angular/router';
import { confirmUnsavedChanges } from '../../shared/unsaved-changes.guard';
import type { ReceptionPage } from './reception-page';

const confirmReceptionExit = confirmUnsavedChanges({
  title: '¿Salir sin registrar el equipo?',
  message: 'Los datos de recepción que ingresaste se perderán. Puedes guardarlos como borrador y retomarlos después.',
  tone: 'warning',
  confirmTone: 'danger',
  cancelText: 'Seguir editando',
  secondaryText: 'Guardar borrador y salir',
  confirmText: 'Salir sin guardar',
});

export const receptionGuard: CanDeactivateFn<ReceptionPage> = (page, ...args) =>
  page.isRegistering() ? false : confirmReceptionExit(page, ...args);

export const RECEPTION_ROUTES: Routes = [{
  path: '',
  canDeactivate: [receptionGuard],
  loadComponent: () => import('./reception-page').then(m => m.ReceptionPage),
}];
