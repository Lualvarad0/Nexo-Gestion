import { expect, test } from '@playwright/test';
import { login, users } from './support';

test('tablero, lista e historial conservan sus vistas y se adaptan al ancho', async ({ page }, info) => {
  await login(page, users.technician);
  for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
    await page.setViewportSize({ width, height });
    await page.goto('/app/servicio-tecnico?vista=bandeja');
    await expect(page.getByRole('heading', { name: 'Servicio técnico', exact: true })).toBeVisible();
    await expect(page.locator('.service-card').first()).toBeAttached();
    await expect(page.getByRole('navigation', { name: 'Vistas de servicio técnico' }).getByRole('link')).toHaveCount(2);
    const board = page.locator('.service-board');
    if (width >= 768) {
      await expect(page.getByRole('region', { name: 'Recibido', exact: true })).toBeVisible();
      const sizes = await board.evaluate(element => ({
        width: element.clientWidth, scrollWidth: element.scrollWidth,
        pageHeight: document.documentElement.scrollHeight, viewport: window.innerHeight,
      }));
      expect(sizes.pageHeight - sizes.viewport).toBeLessThanOrEqual(2);
      if (width < 1500) expect(sizes.scrollWidth).toBeGreaterThan(sizes.width);
    } else {
      await expect(page.getByRole('group', { name: 'Estados de órdenes' })).toBeVisible();
      await expect(page.getByRole('group', { name: 'Vista de órdenes' })).toBeHidden();
      const firstWithOrders = page.getByRole('group', { name: 'Estados de órdenes' }).getByRole('button', { name: /[1-9]\d*$/ }).first();
      await firstWithOrders.click();
      await expect(firstWithOrders).toHaveAttribute('aria-pressed', 'true');
      await page.locator('.service-column.mobile-active').getByRole('button', { name: /Mover ST-/ }).first().click();
      const dialog = page.getByRole('dialog', { name: /Mover ST-/ });
      await expect(dialog).toBeVisible();
      const bounds = (await dialog.boundingBox())!;
      expect(bounds.y + bounds.height).toBeCloseTo(height, 0);
      await page.keyboard.press('Escape');
    }
    await info.attach(`tablero-${width}x${height}`, { body: await page.screenshot({ animations: 'disabled' }), contentType: 'image/png' });
  }
  await page.setViewportSize({ width: 1366, height: 768 });
  await page.getByRole('button', { name: 'Lista', exact: true }).click();
  await expect(page.getByRole('table')).toBeVisible();
  await expect(page).toHaveURL(/vista=lista/);
  await page.getByRole('button', { name: 'Falla reportada' }).click();
  await expect(page).toHaveURL(/orden=falla/);
  await page.getByRole('link', { name: 'Historial por serie' }).click();
  await page.getByRole('searchbox', { name: 'Número de serie' }).fill('E2E-NO-EXISTE');
  await expect(page.getByText('No hay equipos con esa serie')).toBeVisible();
  await expect(page.locator('.history-card').getByRole('link')).toHaveAttribute('href', /serie=E2E-NO-EXISTE/);
});
