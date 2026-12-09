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

  test('registra un cliente, agrega una nota y un seguimiento', async ({ page }) => {
    const id = `09${Date.now().toString().slice(-8)}`;
    await page.goto('/app/clientes/directorio');
    await page.getByRole('button', { name: 'Registrar cliente' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Nombre o razón social').fill(`Cliente E2E ${id}`);
    await dialog.getByLabel('Cédula o RUC').fill(id);
    await dialog.getByLabel('Tipo de persona').selectOption('Natural');
    await expect(dialog.getByLabel('Tamaño de empresa')).toBeDisabled();
    await dialog.getByRole('button', { name: 'Registrar cliente' }).click();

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
