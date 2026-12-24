import { expect, test } from '@playwright/test';
import { login, users } from './support';

test.use({ serviceWorkers: 'block' });

test('la cuenta de plataforma está disponible al pie en escritorio, riel y móvil', async ({ page }) => {
  await login(page, users.superadmin);
  for (const width of [1366, 1000, 390]) {
    await page.setViewportSize({ width, height: 844 });
    await expect(page.locator('nx-platform-header').getByRole('button', { name: /cuenta|usuario/i })).toHaveCount(0);
    const trigger = page.getByRole('button', { name: 'Menú de cuenta', exact: true });
    await trigger.click();
    const menu = page.getByRole('menu', { name: 'Cuenta' });
    await expect(menu.getByRole('menuitem', { name: 'Mi perfil' })).toBeVisible();
    await expect(menu.getByRole('menuitem', { name: 'Cerrar sesión' })).toBeVisible();
    const from = (await trigger.boundingBox())!;
    const to = (await menu.boundingBox())!;
    if (width === 1000) expect(to.x).toBeGreaterThanOrEqual(from.x + from.width);
    else expect(to.y + to.height).toBeLessThanOrEqual(from.y);
    await page.keyboard.press('Escape');
    await expect(trigger).toBeFocused();
  }
});

test('el propietario abre Configuración desde la cuenta y puede recorrer sus pestañas', async ({ page }, info) => {
  await login(page, users.owner);
  await expect(page.locator('nx-company-header').getByRole('button', { name: 'Menú de cuenta' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Menú de cuenta' }).click();
  await page.getByRole('menuitem', { name: 'Configuración de la empresa' }).click();
  await expect(page).toHaveURL(/\/configuracion\/empresa$/);
  await page.goto('/app/configuracion/servicio-tecnico/comprobante');
  await expect(page.getByRole('tab', { name: 'Comprobante' })).toHaveAttribute('aria-selected', 'true');
  await page.getByRole('tab', { name: 'Órdenes' }).click();
  await expect(page).toHaveURL(/\/servicio-tecnico\/ordenes$/);
  await expect(page.getByLabel('Ámbar desde (días)')).toBeVisible();
  for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
    await page.setViewportSize({ width, height });
    await page.goto('/app/configuracion/servicio-tecnico/ordenes');
    await expect(page.getByRole('tablist').getByRole('tab')).toHaveText(['Órdenes', 'Comprobante', 'Recordatorios', 'WhatsApp', 'Pagos']);
    await expect(page.getByLabel('Rojo desde (días)')).toBeVisible();
    await info.attach(`reglas-${width}x${height}`, { body: await page.screenshot(), contentType: 'image/png' });
    await page.goto('/app/perfil/datos');
    await expect(page.getByRole('tablist').getByRole('tab')).toHaveCount(5);
    await info.attach(`perfil-${width}x${height}`, { body: await page.screenshot(), contentType: 'image/png' });
  }
});

test('un técnico conserva su edición al cambiar de pestaña y no abre Configuración', async ({ page }) => {
  await login(page, users.technician);
  await page.goto('/app/configuracion/servicio-tecnico');
  await expect(page).toHaveURL(/\/app\/sin-acceso/);
  await expect(page.getByRole('status').getByText('Solo el propietario o un administrador puede configurar la empresa.')).toBeVisible();

  await page.goto('/app/perfil');
  await expect(page).toHaveURL(/\/perfil\/datos$/);
  const city = page.getByLabel('Ciudad');
  const previous = await city.locator('option:checked').textContent();
  const draft = previous === 'Durán' ? 'Cuenca' : 'Durán';
  await city.selectOption({ label: draft });
  await page.getByRole('tab', { name: 'Notificaciones' }).click();
  await expect(page).toHaveURL(/\/perfil\/notificaciones$/);
  await expect(page.getByText('Tienes cambios sin guardar')).toBeVisible();
  await page.getByRole('tab', { name: 'Datos personales' }).click();
  await expect(city.locator('option:checked')).toHaveText(draft);
  await page.getByRole('button', { name: 'Descartar' }).click();
  await expect(city.locator('option:checked')).toHaveText(previous ?? 'Seleccionar');
});

test('la paleta se ancla arriba y abre una coincidencia exacta con Enter', async ({ page }, info) => {
  await login(page, users.technician);
  for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
    await page.setViewportSize({ width, height });
    await expect(page.getByRole('button', { name: 'Abrir búsqueda global' })).toBeVisible();
    await page.keyboard.press(width === 390 ? '/' : 'Control+k');
    const dialog = page.getByRole('dialog', { name: 'Búsqueda global' });
    const input = dialog.getByRole('combobox');
    await expect(input).toBeFocused();
    await expect(dialog.getByRole('option', { name: /Equipo recibido/ })).toBeVisible();
    const box = (await dialog.boundingBox())!;
    expect(box.y).toBeCloseTo(width === 390 ? 0 : height * 0.12, 0);
    await info.attach(`paleta-${width}x${height}`, { body: await page.screenshot(), contentType: 'image/png' });
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
  }
  await page.keyboard.press('Control+k');
  const field = page.getByRole('combobox', { name: /Buscar clientes, órdenes/ });
  await field.fill('ST-1042');
  await field.press('Enter');
  await expect(page).toHaveURL(/\/app\/servicio\/ordenes\//);
  await page.keyboard.press('Control+k');
  await expect(page.getByRole('group', { name: 'Recientes' })).toContainText('ST-1042');
});
