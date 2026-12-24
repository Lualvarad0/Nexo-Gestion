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
  await expect(page.getByRole('table')).toHaveCount(0);
  await expect(page.getByRole('article', { name: /^ST-/ }).first()).toBeVisible();
});

test('el menú móvil muestra todos los módulos disponibles y se cierra con el overlay', async ({ page }) => {
  await login(page, users.owner);
  const toggle = page.getByRole('button', { name: 'Abrir menú' });
  await toggle.click();
  const drawer = page.getByRole('dialog', { name: 'Menú de navegación' });
  for (const name of ['Inicio', 'Clientes', 'Ventas', 'Servicio técnico', 'Visitas en sitio', 'Calendario', 'Productos y stock', 'Herramientas y kits', 'Compras y pedidos', 'Reportes', 'Equipo y permisos'])
    await expect(drawer.getByRole('link', { name }).first()).toBeAttached();
  await page.getByRole('button', { name: 'Cerrar navegación' }).click({ position: { x: 300, y: 100 } });
  await expect(drawer).toBeHidden();
  await expect(toggle).toBeFocused();
});
