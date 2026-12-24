import { Locator, Page, expect, test } from '@playwright/test';
import { MAILPIT, ensureStock, login, users } from './support';

/** Elige la opción de un select cuyo texto contiene `text`. */
async function pick(select: Locator, text: string): Promise<void> {
  const label = (await select.locator('option', { hasText: text }).first().textContent())?.trim() ?? text;
  await select.selectOption({ label });
}

/** Registra la venta abierta en «Registrar venta» y devuelve el número de factura del aviso. */
async function confirmSale(page: Page): Promise<string> {
  await page.getByRole('button', { name: 'Registrar venta y factura' }).click();
  // Si al cliente le faltan datos para facturar, la pantalla los pide antes de confirmar.
  const confirm = page.getByRole('dialog').getByRole('button', { name: 'Confirmar venta' });
  const missing = page.getByRole('dialog', { name: 'Completa los datos para facturar' });
  await expect(confirm.or(missing.getByRole('heading'))).toBeVisible();
  if (await missing.isVisible()) {
    // Con cédula de ejemplo no válida se factura a consumidor final; si falta el celular, se completa.
    if (await missing.getByLabel(/^Cédula o RUC/).isVisible()) await missing.getByRole('button', { name: 'Seguir como consumidor final' }).click();
    else {
      await missing.getByLabel(/^Celular/).fill('09' + String(Date.now()).slice(-8));
      await missing.getByRole('button', { name: 'Guardar y continuar' }).click();
    }
  }
  await confirm.click();
  const toast = page.getByText(/Venta \d{3}-\d{3}-\d{9} registrada/);
  await expect(toast).toBeVisible();
  return /\d{3}-\d{3}-\d{9}/.exec((await toast.textContent()) ?? '')![0];
}

/** Abre «Registrar venta» con el cliente y el producto con más unidades en la tienda (las pruebas van gastando stock). */
async function newSale(page: Page, customerId: string): Promise<void> {
  await page.goto('/app/ventas/nueva');
  await pick(page.getByRole('combobox', { name: /^Cliente/ }), customerId);
  const select = page.getByLabel('Producto a agregar');
  const labels = await select.locator('option').allTextContents();
  const best = labels.map((l) => ({ l: l.trim(), n: Number(/\((\d+) disp\.\)$/.exec(l.trim())?.[1] ?? 0) })).sort((a, b) => b.n - a.n)[0];
  await select.selectOption({ label: best.l });
  await page.getByRole('button', { name: 'Agregar', exact: true }).click();
}

test.describe('Ventas', () => {
  test.beforeEach(async ({ page, request }) => {
    await ensureStock(request, ['TPL-C6', 'TPL-SG108', 'LOG-M170', 'KNG-A400-480'], 'Tienda Centro');
    await login(page, users.owner);
  });

  test('una venta con tarjeta aplica el precio con tarjeta y abre la factura', async ({ page }) => {
    await newSale(page, '0923456781');
    const cash = await page.locator('tbody tr').first().locator('td').nth(3).textContent();
    await page.getByRole('button', { name: 'Tarjeta', exact: true }).click();
    await expect(page.getByRole('columnheader', { name: 'Precio tarjeta' })).toBeVisible();
    await expect(page.locator('tbody tr').first().locator('td').nth(3)).not.toHaveText(cash ?? '');

    const invoice = await confirmSale(page);
    await expect(page).toHaveURL(/\/app\/ventas\/facturas/);
    await expect(page.getByRole('heading', { name: `Factura ${invoice}` })).toBeVisible();
    await expect(page.getByRole('dialog')).toContainText('Tienda Centro');
  });

  test('una venta a crédito queda con saldo y se cobra desde Pagos y abonos', async ({ page }) => {
    await newSale(page, '0991998877001');
    await page.getByRole('button', { name: 'Crédito 30 días' }).click();
    await expect(page.getByLabel('Pago recibido ahora')).toHaveValue('0');
    const invoice = await confirmSale(page);

    await page.goto('/app/ventas/pagos');
    const row = page.getByRole('row', { name: new RegExp(invoice) });
    await expect(row.getByText('Saldo pendiente')).toBeVisible();
    await row.getByRole('button', { name: 'Registrar pago' }).click();
    await expect(page.getByRole('dialog').getByText('Se registrará como pago completo.')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: 'Registrar pago' }).click();
    await expect(page.getByText(/Pago de \$[\d.]+ registrado\./)).toBeVisible();
    await expect(page.getByRole('row', { name: new RegExp(invoice) }).getByRole('button', { name: 'Registrar pago' })).toHaveCount(0);
  });

  test('una venta pendiente de retiro envía el recordatorio por correo y se entrega', async ({ page, request }) => {
    await newSale(page, '0992765432001');
    await page.getByLabel('Entrega').selectOption({ label: 'Pendiente de retiro por el cliente' });
    const invoice = await confirmSale(page);

    await page.goto('/app/ventas/entregas');
    const row = page.getByRole('row', { name: new RegExp(invoice) });
    await row.getByRole('button', { name: 'Recordar' }).click();
    await expect(page.getByRole('dialog').getByLabel(/Enviar al cliente por correo/)).toBeChecked();
    await page.getByRole('dialog').getByRole('button', { name: 'Enviar recordatorio' }).click();
    await expect(page.getByText('Recordatorio enviado.')).toBeVisible();
    await expect(page.getByRole('row', { name: new RegExp(invoice) }).getByRole('button', { name: '2 aviso(s)' })).toBeVisible();

    await expect
      .poll(async () => {
        const search = await request.get(`${MAILPIT}/api/v1/search`, { params: { query: `to:"fruiz@elahorro.ec" ${invoice}` } });
        return ((await search.json()) as { messages: { Subject: string }[] }).messages[0]?.Subject ?? '';
      })
      .toContain('está lista para retirar');

    await page.getByRole('row', { name: new RegExp(invoice) }).getByRole('button', { name: 'Registrar entrega' }).click();
    await page.getByLabel('Nombre de quien retira').fill('Fabián Ruiz');
    await page.getByLabel('Cédula').fill('0912345678');
    await page.getByRole('button', { name: 'Confirmar entrega' }).click();
    await expect(page.getByText('Entrega registrada.')).toBeVisible();
    await expect(page.getByRole('row', { name: /Fabián Ruiz/ }).first()).toContainText(invoice);
  });

  test('un pedido listo para despacho se factura y queda entregado', async ({ page }) => {
    await page.goto('/app/compras/pedidos');
    const firstCode = () => page.locator('tbody tr').first().locator('td').first().innerText();
    await expect(page.locator('tbody tr').first()).toBeVisible();
    const before = (await firstCode()).trim();
    await page.getByRole('button', { name: 'Nuevo pedido' }).click();
    const dialog = page.getByRole('dialog');
    await pick(dialog.getByLabel('Cliente'), '0990012345001');
    await pick(dialog.getByLabel('Producto', { exact: true }), 'LOG-M170');
    await dialog.getByLabel('Precio unitario').fill('15');
    await dialog.getByLabel('Abono inicial').fill('15');
    await dialog.getByRole('button', { name: 'Confirmar pedido' }).click();
    await expect(page.getByText('Pedido confirmado.')).toBeVisible();

    await expect.poll(async () => (await firstCode()).trim()).not.toBe(before);
    const code = (await firstCode()).trim();
    await page.locator('tbody tr').first().getByRole('button', { name: 'Listo para despacho' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Marcar listo' }).click();
    await page.locator('tbody tr').first().getByRole('link', { name: 'Facturar' }).click();

    await expect(page.getByLabel('Facturar un pedido del cliente')).toContainText(code);
    await expect(page.getByRole('columnheader', { name: 'Precio del pedido' })).toBeVisible();
    await expect(page.getByText('Abonos del pedido')).toBeVisible();
    await confirmSale(page);

    await page.goto('/app/compras/pedidos');
    await expect(page.getByRole('row', { name: new RegExp(code) }).getByText('Entregado')).toBeVisible();
  });

  test('la ficha del cliente muestra sus facturas y saldos', async ({ page }) => {
    await page.goto('/app/clientes/directorio');
    await expect(page.getByRole('columnheader', { name: 'Comprado' })).toBeVisible();
    await page.getByRole('link', { name: 'Unidad Educativa San Gabriel' }).click();
    await page.getByRole('button', { name: 'Compras y pedidos' }).click();
    await expect(page.getByRole('cell', { name: '001-002-000004401' })).toBeVisible();
    await page.getByRole('button', { name: 'Pagos y saldos' }).click();
    await expect(page.getByRole('row', { name: /001-002-000004401/ }).getByText('Vencido')).toBeVisible();
  });
});

// Fuera del grupo: no necesita la sesión del propietario que abre el beforeEach.
test('el técnico no tiene acceso a ventas', async ({ page }) => {
  await login(page, users.technician);
  await page.goto('/app/ventas/facturas');
  await expect(page.getByText('No tienes acceso')).toBeVisible();
});
