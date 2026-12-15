import { expect, test } from '@playwright/test';
import { login, users } from './support';

test('distingue recepción y servicio en sitio y permite descartar el borrador', async ({ page }) => {
  await login(page, users.technician);
  await page.locator('nx-company-header').getByRole('button', { name: 'Nuevo', exact: true }).click();
  const menu = page.getByRole('menu');
  await expect(menu.getByRole('menuitem', { name: /Equipo recibido/ })).toHaveAttribute('href', '/app/servicio-tecnico/recepcion');
  await expect(menu.getByRole('menuitem', { name: 'Servicio en sitio' })).toHaveAttribute('href', '/app/servicio-tecnico/en-sitio');
  await menu.getByRole('menuitem', { name: 'Servicio en sitio' }).click();
  await expect(page.getByRole('heading', { name: 'Nuevo servicio en sitio' })).toBeVisible();
  await expect(page.getByRole('combobox', { name: 'Cliente' })).toBeVisible();

  await page.locator('h1').focus();
  await page.keyboard.press('n');
  await expect(page).toHaveURL(/servicio-tecnico\/recepcion$/);
  await expect(page.getByRole('heading', { name: 'Registrar equipo recibido' })).toBeVisible();
  await expect(page.getByText('Historial por serie', { exact: true })).toHaveCount(0);

  await page.getByLabel('Problema reportado por el cliente').fill('Falla al conectar el cable.');
  await page.locator('nx-reception-page').getByRole('button', { name: 'Cancelar', exact: true }).filter({ visible: true }).click();
  await page.getByRole('button', { name: 'Guardar borrador y salir' }).click();
  await page.goto('/app/servicio-tecnico/recepcion');
  await expect(page.getByText(/Tienes un borrador sin terminar de hace/)).toBeVisible();
  await page.getByRole('button', { name: 'Descartar', exact: true }).click();
  const dialog = page.getByRole('alertdialog', { name: '¿Descartar el borrador de recepción?' });
  await dialog.getByRole('button', { name: 'Conservar borrador' }).click();
  await expect(page.getByRole('button', { name: 'Recuperar borrador' })).toBeVisible();
  await page.getByRole('button', { name: 'Descartar', exact: true }).click();
  await dialog.getByRole('button', { name: 'Descartar borrador' }).click();
  await page.reload();
  await expect(page.getByRole('button', { name: 'Recuperar borrador' })).toHaveCount(0);
});

test('abre el formulario de cliente y el diálogo de visita desde rutas distintas', async ({ page }) => {
  await login(page, users.owner);
  await page.locator('nx-company-header').getByRole('button', { name: 'Nuevo', exact: true }).click();
  const menu = page.getByRole('menu');
  const hrefs = await menu.getByRole('menuitem').evaluateAll(items => items.map(item => item.getAttribute('href')));
  expect(hrefs).toHaveLength(4);
  expect(new Set(hrefs).size).toBe(4);
  await menu.getByRole('menuitem', { name: 'Nuevo cliente', exact: true }).click();
  await expect(page).toHaveURL(/\/clientes\/nuevo$/);
  await expect(page.getByRole('heading', { name: 'Nuevo cliente' })).toBeVisible();
  await page.locator('nx-company-header').getByRole('button', { name: 'Nuevo', exact: true }).click();
  await menu.getByRole('menuitem', { name: 'Agendar visita', exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'Asignar visita' })).toBeVisible();
});
