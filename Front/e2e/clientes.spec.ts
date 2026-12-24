import { expect, test } from '@playwright/test';
import { login, users } from './support';

test.describe('Clientes', () => {
  test.beforeEach(async ({ page }) => {
    await login(page, users.owner);
  });

  test('filtra el directorio combinando clasificaciones', async ({ page }) => {
    await page.goto('/app/clientes/directorio');
    await page.getByRole('button', { name: 'Grande' }).click();
    await page.getByLabel('Relación comercial').selectOption('Distribuidor');
    await expect(page.getByRole('link', { name: 'Distribuidora El Ahorro' })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Clínica Santa Lucía' })).toHaveCount(0);
  });

  test('valida documentos, conserva el contacto y abre la versión rápida sin desbordamiento', async ({ page }) => {
    await page.goto('/app/clientes/nuevo');
    const number = page.locator('input[formcontrolname="number"]');
    const badge = page.locator('nx-customer-editor .badge');
    await number.fill('0912345674');
    await expect(badge).toHaveText('No válida');
    await number.fill('0912345675');
    await expect(badge).toHaveText('✓ Válida');
    await page.locator('input[formcontrolname="mobile"]').first().fill('991234567');
    await page.getByRole('radio', { name: 'Empresa' }).click();
    await expect(number).toHaveAttribute('maxlength', '13');
    await number.fill('0992345674001');
    await expect(badge).toHaveText('Revisar');
    await number.fill('0992345675001');
    await expect(badge).toHaveText('✓ Válido');
    await expect(page.locator('input[formcontrolname="mobile"]').first()).toHaveValue('991234567');
    for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
      await page.setViewportSize({ width, height });
      await page.getByText('Versión rápida', { exact: true }).click();
      await expect(page.getByRole('dialog', { name: 'Cliente rápido' })).toBeVisible();
      await expect(page.locator('.drw .pfx')).toHaveText('+593');
      expect(await page.locator('main, nx-customer-editor, .drw').evaluateAll(nodes =>
        nodes.every(n => n.scrollWidth <= n.clientWidth))).toBe(true);
      await page.keyboard.press('Escape');
    }
  });

  test('registra un cliente, agrega una nota y un seguimiento', async ({ page }) => {
    const id = `QA${Date.now()}`;
    await page.goto('/app/clientes/directorio');
    await page.getByRole('button', { name: 'Registrar cliente' }).click();
    await expect(page).toHaveURL(/\/clientes\/nuevo$/);
    await page.getByRole('button', { name: 'Pasaporte' }).click();
    await page.getByLabel('Nombres', { exact: true }).fill(`Cliente E2E ${id}`);
    await page.locator('input[formcontrolname="number"]').fill(id);
    await page.getByRole('button', { name: 'Guardar cliente' }).click();
    await expect(page).toHaveURL(/\/clientes\/directorio\//);

    await expect(page.getByRole('heading', { name: `Cliente E2E ${id}` })).toBeVisible();
    await page.getByRole('button', { name: 'Notas' }).click();
    await page.getByLabel('Nueva nota').fill('Prefiere que lo llamen por la tarde.');
    await page.getByRole('button', { name: 'Agregar nota' }).click();
    await expect(page.getByText('Prefiere que lo llamen por la tarde.')).toBeVisible();

    await page.getByRole('button', { name: 'Nuevo seguimiento' }).click();
    await page.getByRole('dialog').getByLabel('Qué hacer').fill('Enviar cotización de mantenimiento');
    await page.getByRole('dialog').getByRole('button', { name: 'Crear seguimiento' }).click();
    await expect(page.getByRole('cell', { name: /Enviar cotización de mantenimiento/ })).toBeVisible();
  });

  test('los seguimientos vencidos se marcan como vencidos', async ({ page }) => {
    await page.goto('/app/clientes/seguimientos');
    const row = page.getByRole('row', { name: /Enviar informe técnico del firewall/ });
    await expect(row.getByText('Vencido')).toBeVisible();
  });

  test('el técnico no tiene acceso a clientes', async ({ browser }) => {
    const page = await (await browser.newContext()).newPage();
    await login(page, users.technician);
    await page.goto('/app/clientes/directorio');
    await expect(page.getByText('No tienes acceso')).toBeVisible();
  });
});
