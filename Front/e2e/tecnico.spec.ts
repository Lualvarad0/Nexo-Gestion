import { expect, test } from '@playwright/test';
import { login, users } from './support';

test.describe('Técnico · servicio técnico', () => {
  test.beforeEach(async ({ page }) => {
    await login(page, users.technician);
  });

  test('ve sus órdenes en el inicio y el menú limitado a su rol', async ({ page }) => {
    await expect(page.getByRole('heading', { name: /, Marco$/ })).toBeVisible();
    await expect(page.getByText('Mis órdenes de trabajo')).toBeVisible();
    const menu = page.getByRole('navigation', { name: 'Navegación principal' });
    for (const name of ['Inicio', 'Clientes', 'Servicio técnico', 'Visitas en sitio', 'Calendario', 'Herramientas y kits'])
      await expect(menu.getByRole('link', { name })).toBeVisible();
    for (const name of ['Ventas', 'Productos y stock', 'Compras y pedidos', 'Reportes', 'Equipo y permisos'])
      await expect(menu.getByRole('link', { name })).toHaveCount(0);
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
    const stage = page.getByRole('region', { name: 'Etapa actual' });
    await stage.getByRole('button', { name: 'Empezar diagnóstico' }).click();
    await expect(stage.getByRole('heading', { name: 'Diagnóstico' })).toBeVisible();

    // Sin diagnóstico y sin una línea con precio no se puede enviar.
    const send = stage.getByRole('button', { name: 'Enviar presupuesto al cliente' });
    await expect(send).toBeDisabled();
    const quote = page.getByRole('region', { name: 'Presupuesto y cobro' });
    await quote.getByRole('button', { name: '+ Agregar línea' }).click();
    await quote.getByLabel('Tipo').selectOption({ label: 'Mano de obra' });
    await quote.getByLabel('Descripción').fill('Cambio de memoria');
    await quote.getByLabel('Precio unitario').fill('20');
    await quote.getByRole('button', { name: 'Agregar', exact: true }).click();
    await expect(quote.getByRole('cell', { name: 'Mano de obra Cambio de memoria' })).toBeVisible();
    await expect(send).toBeDisabled();
    await stage.getByLabel('¿Qué encontraste?').fill('Memoria RAM defectuosa');
    await send.click();
    await expect(stage.getByRole('heading', { name: 'Esperando que el cliente apruebe' })).toBeVisible();

    await page.getByLabel('Nueva observación').fill('Cliente aprobó por teléfono.');
    await page.getByRole('button', { name: 'Agregar nota' }).click();
    await expect(page.getByText('Cliente aprobó por teléfono.')).toBeVisible();
  });

  test('la entrega exige los requisitos de la empresa', async ({ page }) => {
    await page.goto('/app/servicio/listos');
    // El técnico no cobra ni entrega: eso es de caja o administración.
    await page.getByRole('row', { name: /ST-1025/ }).click();
    const stage = page.getByRole('region', { name: 'Etapa actual' });
    await expect(stage.getByRole('button', { name: 'Cobrar y entregar' })).toBeDisabled();
    const order = page.url();
    await page.context().clearCookies();
    await login(page, users.owner);
    await page.goto(order);
    // Quien sí puede entregar necesita la firma y el cobro del saldo.
    await expect(stage.getByLabel('Firma de quien retira')).toBeVisible();
    for (const button of await stage.getByRole('button', { name: /entregar/i }).all()) await expect(button).toBeDisabled();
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

