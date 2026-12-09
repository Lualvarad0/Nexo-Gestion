import { expect, test } from '@playwright/test';
import { login, users } from './support';

test('en el celular el menú se cierra al navegar y las tablas se muestran como tarjetas', async ({ page }) => {
  await login(page, users.technician);
  const navigation = page.getByRole('navigation', { name: 'Navegación principal' });
  await expect(navigation).toBeHidden();
  await page.getByRole('button', { name: 'Abrir menú' }).click();
  await navigation.getByRole('link', { name: 'Servicio técnico' }).click();
  await expect(navigation).toBeHidden();
  await expect(page).toHaveURL(/\/app\/servicio/);
  await expect(page.locator('table.data thead')).toBeHidden();
  await expect(page.locator('table.data td[data-label="Orden"]').first()).toBeVisible();
});

test('el menú móvil muestra todos los módulos disponibles y se cierra con el overlay', async ({ page }) => {
  await login(page, users.owner);
  const toggle = page.getByRole('button', { name: 'Abrir menú' });
  await toggle.click();
  const drawer = page.getByRole('dialog', { name: 'Menú de navegación' });
  await expect(drawer.getByRole('link', { name: 'Configuración' })).toBeVisible();
  await page.getByRole('button', { name: 'Cerrar navegación' }).click({ position: { x: 300, y: 100 } });
  await expect(drawer).toBeHidden();
  await expect(toggle).toBeFocused();
});
