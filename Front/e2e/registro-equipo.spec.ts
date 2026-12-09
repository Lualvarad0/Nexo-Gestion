import { expect, test } from '@playwright/test';
import { login, users } from './support';

test('registra un router con una foto desde el formulario de recepción', async ({ page, request }) => {
  await login(page, users.technician);
  for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
    await page.setViewportSize({ width, height });
    await page.goto('/app/servicio-tecnico/recepcion');
    await expect(page.getByRole('heading', { name: 'Registrar equipo recibido' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Resumen de la orden' })).toBeAttached();
    const layout = page.locator('.intake-layout');
    const columns = await layout.evaluate(element => getComputedStyle(element).gridTemplateColumns.split(' ').length);
    expect(columns).toBe(width >= 1150 ? 2 : 1);
    expect(await layout.evaluate(element => element.scrollWidth - element.clientWidth)).toBeLessThanOrEqual(2);
    await test.info().attach(`recepcion-${width}x${height}`, { body: await page.screenshot(), contentType: 'image/png' });
  }

  await page.getByRole('combobox', { name: 'Cliente' }).fill('an');
  await page.getByRole('listbox', { name: 'Clientes encontrados' }).getByRole('button').first().click();
  await page.getByText('Router / red', { exact: true }).click();
  await page.getByLabel('Marca').fill('TP-Link');
  await page.getByLabel('Modelo').fill('Archer AX55');
  await page.getByLabel('Número de serie').fill(`E2E-ROUTER-${Date.now()}`);
  await page.getByLabel('Dirección MAC').fill('AA:BB:CC:00:11:22');
  await page.getByLabel('IP de administración').fill('192.168.1.1');
  await page.getByLabel('Problema reportado por el cliente').fill('Pierde la conexión cada vez que se reinicia.');
  const png = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 32;
    canvas.height = 24;
    const context = canvas.getContext('2d')!;
    context.fillStyle = '#123456';
    context.fillRect(0, 0, 32, 24);
    return canvas.toDataURL('image/png').split(',')[1];
  });
  await page.locator('input[type=file]').setInputFiles({
    name: 'router.png', mimeType: 'image/png',
    buffer: Buffer.from(png, 'base64'),
  });
  await expect(page.getByRole('button', { name: 'Quitar foto Frontal' })).toBeVisible();
  await page.getByLabel('Imprimir comprobante con código QR').uncheck();
  const whatsApp = page.getByLabel('Enviar comprobante por WhatsApp');
  if (await whatsApp.isEnabled()) await whatsApp.uncheck();
  const submitted = page.waitForResponse(response =>
    response.url().endsWith('/api/servicio/ordenes/recepcion') && response.request().method() === 'POST',
  );
  await page.getByRole('button', { name: 'Registrar orden', exact: true }).click();
  const response = await submitted;
  expect(response.ok(), await response.text()).toBe(true);
  const result = await response.json() as { codigo: string; seguimientoUrl: string };
  await expect(page.getByRole('heading', { name: `Orden ${result.codigo} creada` })).toBeVisible();
  await expect(page.getByText(/Archer AX55.*1 foto/)).toBeVisible();
  expect((await request.get(new URL(result.seguimientoUrl, page.url()).pathname)).ok()).toBe(true);
});



