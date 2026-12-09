import { expect, test } from '@playwright/test';
import { login, users } from './support';

test.describe('Técnico · servicio técnico', () => {
  test.beforeEach(async ({ page }) => {
    await login(page, users.technician);
  });

  test('ve sus órdenes en el inicio y el menú limitado a su rol', async ({ page }) => {
    await expect(page.getByRole('heading', { name: 'Panel general' })).toBeVisible();
    await expect(page.getByText('Mis órdenes de trabajo')).toBeVisible();
    const menu = page.locator('aside nav');
    await expect(menu.getByRole('link')).toHaveText(['Inicio', 'Calendario', 'Inventario', 'Servicio técnico', 'Mis visitas']);
  });

  test('recibe un equipo y sigue el flujo de estados', async ({ page }) => {
    await page.goto('/app/servicio/recepcion');
    await page.getByRole('combobox', { name: 'Cliente' }).fill('an');
    await page.getByRole('listbox', { name: 'Clientes encontrados' }).getByRole('button').first().click();
    await page.getByLabel('Imprimir comprobante con código QR').uncheck();
    const whatsApp = page.getByLabel('Enviar comprobante por WhatsApp');
    if (await whatsApp.isEnabled()) await whatsApp.uncheck();
    await page.getByLabel('Marca').fill('Asus');
    await page.getByLabel('Modelo').fill('VivoBook 15');
    await page.getByLabel('Número de serie').fill(`E2E${Date.now().toString(36).toUpperCase()}`);
    await page.getByLabel('Problema reportado por el cliente').fill('Se reinicia al abrir varias pestañas');
    await page.getByRole('button', { name: 'Registrar y generar orden' }).click();

    await expect(page.getByRole('heading', { name: /Orden ST-\d+ creada/ })).toBeVisible();
    await page.getByRole('link', { name: 'Ver la orden' }).click();
    await page.getByRole('button', { name: 'Iniciar diagnóstico' }).click();
    await expect(page.getByText('Estado actualizado: En diagnóstico.')).toBeVisible();

    await page.getByRole('button', { name: 'Enviar presupuesto a aprobación' }).click();
    await expect(page.getByText('Escribe el diagnóstico antes de enviarlo a aprobación.')).toBeVisible();

    await page.getByLabel('Diagnóstico', { exact: true }).fill('Memoria RAM defectuosa');
    await page.getByRole('button', { name: 'Enviar presupuesto a aprobación' }).click();
    await expect(page.getByText('Estado actualizado: Pendiente de aprobación.')).toBeVisible();

    await page.getByLabel('Nueva observación').fill('Cliente aprobó por teléfono.');
    await page.getByRole('button', { name: 'Agregar nota' }).click();
    await expect(page.getByText('Cliente aprobó por teléfono.')).toBeVisible();
  });

  test('la entrega exige los requisitos de la empresa', async ({ page }) => {
    await page.goto('/app/servicio/listos');
    await page.getByRole('link', { name: /^ST-/ }).first().click();
    await page.getByRole('button', { name: 'Marcar como entregado' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', { name: 'Continuar' }).click();
    await expect(dialog.getByText(/^Falta:/)).toBeVisible();
    await dialog.getByRole('button', { name: 'Cancelar' }).click();
  });

  test('ve las herramientas del taller y solo las presta a su nombre', async ({ page }) => {
    await page.goto('/app/inventario');
    await expect(page).toHaveURL(/inventario\/repuestos/);
    await page.getByRole('tab', { name: /Herramientas/ }).click();
    // Inventario: el alta, el mantenimiento y la baja son de bodega o administración; el técnico presta a su nombre.
    await expect(page.getByRole('button', { name: 'Agregar herramienta' })).toHaveCount(0);
    await expect(page.getByRole('cell', { name: /^Multímetro Fluke 117/ })).toBeVisible();
  });
});

