import { expect, test } from '@playwright/test';
import { login, users } from './support';

test.describe('Inventario y stock', () => {
  test.beforeEach(async ({ page }) => {
    await login(page, users.inventory);
  });

  test('el resumen de stock muestra indicadores y existencias por ubicación', async ({ page }) => {
    await page.goto('/app/stock/resumen');
    await expect(page.getByRole('heading', { name: 'Resumen de stock' })).toBeVisible();
    await expect(page.getByText('Unidades en stock')).toBeVisible();
    await expect(page.getByText('Bodega Central').first()).toBeVisible();
  });

  test('ingresa mercadería y se refleja en existencias y movimientos', async ({ page }) => {
    await page.goto('/app/stock/ingreso');
    await page.getByLabel('Ubicación de ingreso').selectOption({ label: 'Tienda Daule · Sucursal Daule' });
    await page.getByLabel('Producto', { exact: true }).first().selectOption({ label: 'Mouse inalámbrico Logitech M170 · LOG-M170' });
    await page.getByLabel('Cantidad').first().fill('3');
    await page.getByLabel('Documento o factura').fill('E2E-FAC-1');
    await page.getByRole('button', { name: 'Registrar ingreso' }).click();

    await expect(page).toHaveURL(/stock\/existencias/);
    await expect(page.getByText('3 unidades ingresadas en Tienda Daule.')).toBeVisible();
    await page.goto('/app/stock/movimientos');
    await expect(page.getByRole('cell', { name: 'E2E-FAC-1' }).first()).toBeVisible();
  });

  test('no permite trasladar más de lo disponible', async ({ page }) => {
    await page.goto('/app/stock/traslados');
    await page.getByRole('button', { name: 'Nuevo traslado' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Producto').selectOption({ label: 'UPS Forza 750 VA · FRZ-NT751' });
    await dialog.getByLabel('Desde').selectOption({ label: 'Tienda Daule · Sucursal Daule' });
    await dialog.getByLabel('Hacia').selectOption({ label: 'Bodega Central · Matriz Guayaquil' });
    await dialog.getByLabel('Cantidad').fill('5');
    await dialog.getByRole('button', { name: 'Trasladar' }).click();
    await expect(dialog.getByText(/Solo hay \d+ disponibles en Tienda Daule/)).toBeVisible();
  });

  test('las ubicaciones registran la entidad que opera una bodega tercerizada', async ({ page }) => {
    await page.goto('/app/inventario/ubicaciones');
    await expect(page.getByRole('heading', { name: 'Matriz Guayaquil' })).toBeVisible();
    await page.getByRole('button', { name: 'Agregar ubicación' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Nombre').fill(`Bodega E2E ${Date.now().toString(36)}`);
    await dialog.getByLabel('Dirección').fill('Km 10 vía a Daule');
    await dialog.getByLabel('¿Quién opera esta ubicación?').selectOption({ label: 'Otra entidad (bodega tercerizada)' });
    await dialog.getByRole('button', { name: 'Agregar ubicación' }).click();
    await expect(dialog.getByText('Registra la entidad que opera la bodega.')).toBeVisible();
    await dialog.getByLabel('Entidad operadora').fill('LogiPacífico S.A.');
    await dialog.getByRole('button', { name: 'Agregar ubicación' }).click();
    await expect(page.getByText(/Operada por LogiPacífico S\.A\./).first()).toBeVisible();
  });
});
