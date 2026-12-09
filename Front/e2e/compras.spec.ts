import { Locator, expect, test } from '@playwright/test';
import { login, users } from './support';

/** Elige la opción de un select cuyo texto contiene `text`. */
async function pick(select: Locator, text: string): Promise<void> {
  const label = (await select.locator('option', { hasText: text }).first().textContent())?.trim() ?? text;
  await select.selectOption({ label });
}

test.describe('Compras y pedidos', () => {
  test.beforeEach(async ({ page }) => {
    await login(page, users.owner);
  });

  test('crea una orden de compra, la recibe y la recepción suma stock', async ({ page }) => {
    await page.goto('/app/compras/proveedores');
    await page.getByRole('row', { name: /Distribuidora Maxtel/ }).getByRole('link', { name: 'Crear orden' }).click();

    const dialog = page.getByRole('dialog');
    await expect(dialog.getByLabel('Proveedor')).toHaveValue(/.+/);
    await pick(dialog.getByLabel('Producto', { exact: true }), 'LOG-M170');
    await dialog.getByLabel('Cantidad', { exact: true }).fill('5');
    await dialog.getByLabel('Costo unitario').fill('7.25');
    await expect(dialog.getByText('$36,25')).toBeVisible();
    await dialog.getByRole('button', { name: 'Crear y enviar' }).click();
    await expect(page.getByText('Orden creada y enviada al proveedor.')).toBeVisible();

    const row = page.locator('tbody tr').first();
    await expect(row.getByText('Enviada')).toBeVisible();
    await row.getByRole('button', { name: 'Registrar recepción' }).click();
    const receive = page.getByRole('dialog');
    await expect(receive.getByLabel(/Cantidad recibida/)).toHaveValue('5');
    await receive.getByLabel('Guía o factura del proveedor').fill('GR-E2E');
    await receive.getByRole('button', { name: 'Registrar recepción' }).click();
    await expect(page.getByText('Recepción registrada: 5 unidades sumadas al stock.')).toBeVisible();
    await expect(page.locator('tbody tr').first().getByText('Recibida', { exact: true })).toBeVisible();

    await page.goto('/app/compras/recepciones');
    await expect(page.getByRole('row', { name: /GR-E2E/ }).first()).toContainText('Distribuidora Maxtel');

    await page.goto('/app/stock/movimientos');
    await expect(page.getByText(/Recepción de orden de compra/).first()).toBeVisible();
  });

  test('confirma un pedido con abono, lo completa y lo deja listo para despacho', async ({ page }) => {
    await page.goto('/app/compras/pedidos');
    await page.getByRole('button', { name: 'Nuevo pedido' }).click();
    const dialog = page.getByRole('dialog');
    await pick(dialog.getByLabel('Cliente'), '0991234567001');
    await pick(dialog.getByLabel('Producto', { exact: true }), 'LOG-M170');
    await dialog.getByLabel('Cantidad', { exact: true }).fill('2');
    await dialog.getByLabel('Precio unitario').fill('15');
    await dialog.getByLabel('Abono inicial').fill('10');
    await dialog.getByRole('button', { name: 'Confirmar pedido' }).click();
    await expect(page.getByText('Pedido confirmado.')).toBeVisible();

    const row = page.locator('tbody tr').first();
    await expect(row).toContainText('2 / 2');
    await expect(row).toContainText('$20,00');
    await row.getByRole('button', { name: 'Registrar abono' }).click();
    await expect(page.getByRole('dialog').getByLabel('Monto')).toHaveValue('20');
    await page.getByRole('dialog').getByRole('button', { name: 'Registrar abono' }).click();
    await expect(page.getByText('Abono registrado.')).toBeVisible();

    await page.locator('tbody tr').first().getByRole('button', { name: 'Listo para despacho' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Marcar listo' }).click();
    await expect(page.locator('tbody tr').first().getByText('Listo para despacho')).toBeVisible();
  });

  test('un pedido con abonos no se puede cancelar', async ({ page }) => {
    await page.goto('/app/compras/pedidos');
    const paid = page.getByRole('row', { name: /PC-0391/ });
    await expect(paid).toBeVisible();
    await expect(paid.getByRole('button', { name: 'Cancelar' })).toHaveCount(0);
  });

  test('el técnico no tiene acceso a compras', async ({ browser }) => {
    const page = await (await browser.newContext()).newPage();
    await login(page, users.technician);
    await page.goto('/app/compras/ordenes');
    await expect(page.getByText('No tienes acceso')).toBeVisible();
  });
});
