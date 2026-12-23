import { expect, test } from '@playwright/test';
import { asTyped, inDays, login, users } from './support';

test.describe('Selector de fecha', () => {
  test('nacimiento: abre en años, sin años futuros, y no acepta una fecha futura ni inexistente', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/clientes/nuevo');
    const field = page.getByLabel('Fecha de nacimiento').first();
    await field.click();
    await field.press('Alt+ArrowDown');
    const dialog = page.getByRole('dialog', { name: 'Elegir una fecha' });
    const thisYear = Number(inDays(0).slice(0, 4));
    await expect(dialog.getByRole('button', { name: String(thisYear), exact: true })).toBeVisible();
    await expect(dialog.getByRole('button', { name: String(thisYear + 1), exact: true })).toHaveCount(0);
    await dialog.getByRole('button', { name: '1990', exact: true }).click();
    await dialog.getByRole('button', { name: 'mayo' }).click();
    await dialog.locator('[data-date="1990-05-24"]').click();
    await expect(field).toHaveValue('24/05/1990');

    await field.fill('');
    await field.pressSequentially('31022000');
    await expect(field).toHaveValue('31/02/2000');
    await expect(page.getByText('Esa fecha no existe')).toBeVisible();
    await field.fill('');
    await field.pressSequentially(asTyped(inDays(1)).replaceAll('/', ''));
    await expect(page.getByText('No puede ser una fecha futura')).toBeVisible();
    await expect(field).toHaveAttribute('aria-invalid', 'true');
  });

  test('visita: teclado, días pasados tachados y Esc cierra sin cambiar', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/visitas/agenda');
    await page.getByRole('button', { name: 'Asignar visita' }).first().click();
    const field = page.getByRole('dialog').getByLabel('Fecha', { exact: true });
    await field.fill(inDays(3));
    await expect(field).toHaveValue(asTyped(inDays(3)));
    await field.press('Alt+ArrowDown');
    const dialog = page.getByRole('dialog', { name: 'Elegir una fecha' });
    await expect(dialog.locator(`[data-date="${inDays(3)}"]`)).toBeFocused();
    await page.keyboard.press('ArrowRight'); // seguidas a propósito, sin esperar el foco
    await page.keyboard.press('Enter');
    await expect(field).toHaveValue(asTyped(inDays(4)));
    await field.press('Alt+ArrowDown');
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await expect(field).toHaveValue(asTyped(inDays(4)));
    await field.fill(inDays(-1));
    await expect(page.getByText('No puede ser una fecha pasada')).toBeVisible();
  });

  test('en el celular se abre como hoja desde abajo y el rango muestra un mes', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await login(page, users.superadmin);
    await page.goto('/plataforma/panel');
    await page.getByRole('button', { name: 'Personalizado' }).click();
    const dialog = page.getByRole('dialog', { name: 'Elegir un rango de fechas' });
    await expect(dialog.locator('nx-month-grid')).toHaveCount(1);
    await expect.poll(async () => { const box = (await dialog.boundingBox())!; return Math.round(box.y + box.height); }).toBe(844);
    expect((await dialog.locator('[data-date]').first().boundingBox())!.height).toBeGreaterThanOrEqual(40);
  });

  test('no queda ningún selector del navegador en las pantallas principales', async ({ page }) => {
    await login(page, users.owner);
    for (const url of ['/app/perfil', '/app/clientes/nuevo', '/app/servicio-tecnico/recepcion', '/app/inventario/movimientos', '/app/calendario']) {
      await page.goto(url);
      await page.waitForLoadState('networkidle');
      await expect(page.locator('input[type="date"]')).toHaveCount(0);
    }
  });
});
