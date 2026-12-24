import { expect, test, type Page } from '@playwright/test';
import { login, users } from './support';

/** Carpeta opcional para guardar capturas de revisión visual (INV_SHOTS=<ruta>). */
const shots = process.env['INV_SHOTS'];

async function shot(page: Page, name: string): Promise<void> {
  if (shots) await page.screenshot({ path: `${shots}/${name}.png`, fullPage: true });
}

test.describe('Inventario de taller', () => {
  test('el administrador ve indicadores, valor del stock y la tabla de repuestos e insumos', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/inventario');
    await expect(page).toHaveURL(/inventario\/repuestos/);
    await expect(page.getByRole('heading', { name: 'Inventario', level: 1 })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Registrar entrada' })).toBeVisible();
    await expect(page.getByText('Valor en stock (al costo)')).toBeVisible();
    await expect(page.getByRole('cell', { name: /^Pasta térmica Arctic MX-4/ })).toBeVisible();
    await expect(page.getByText('Insumo · costo interno').first()).toBeVisible();
    await expect(page.getByText('Insumo · se cobra por metro')).toBeVisible();
    for (const [w, h] of [[1920, 1000], [1366, 768]] as const) {
      await page.setViewportSize({ width: w, height: h });
      await shot(page, `repuestos-${w}`);
    }

    // El indicador «Bajo el mínimo» funciona como filtro.
    await page.getByRole('button', { name: /Bajo el mínimo/ }).click();
    await expect(page.getByRole('button', { name: /Bajo el mínimo/ })).toHaveAttribute('aria-pressed', 'true');
    await expect(page.getByRole('cell', { name: /^Bisagra Lenovo IdeaPad 3/ })).toBeVisible();

    await page.getByRole('tab', { name: /Herramientas/ }).click();
    await expect(page).toHaveURL(/inventario\/herramientas/);
    await expect(page.getByRole('button', { name: 'Agregar herramienta' })).toBeVisible();
    await shot(page, 'herramientas-1366');
    await page.getByRole('tab', { name: /Kits|Mi kit/ }).click();
    await expect(page.getByLabel('Kit de')).toBeVisible();
    await shot(page, 'kits-1366');
    await page.getByRole('tab', { name: 'Movimientos' }).click();
    await expect(page.getByRole('combobox', { name: 'Tipo de movimiento' })).toBeVisible();
    await expect(page.getByRole('table')).toBeVisible();
    // La exportación completa no viene en el plan Profesional.
    await expect(page.getByRole('button', { name: 'Exportar a Excel' })).toHaveCount(0);
    await shot(page, 'movimientos-1366');
  });

  test('los movimientos se exportan a Excel cuando el plan lo incluye', async ({ browser, baseURL }) => {
    // Sin service worker: si responde él, la prueba no puede cambiar el plan de la sesión.
    const context = await browser.newContext({ baseURL, serviceWorkers: 'block' });
    const page = await context.newPage();
    await page.route(/\/api\/v1\/auth\/(login|refresh)$/, async (route) => {
      const response = await route.fetch();
      const result = await response.json();
      const workspace = result.session?.workspace;
      if (workspace) workspace.features = [...workspace.features, 'FullExport'];
      await route.fulfill({ response, json: result });
    });
    await login(page, users.owner);
    await page.goto('/app/inventario/movimientos');
    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: 'Exportar a Excel' }).click();
    expect((await download).suggestedFilename()).toMatch(/\.(xlsx|csv)$/);
    await context.close();
  });

  test('bodega registra una entrada por compra y queda en movimientos', async ({ page }) => {
    await login(page, users.inventory);
    await page.goto('/app/inventario/repuestos');
    await page.getByRole('button', { name: 'Registrar entrada' }).click();
    const dialog = page.getByRole('dialog');
    const invoice = `E2E-${Date.now().toString(36)}`;
    await dialog.getByLabel('Proveedor').fill('Intcomex Ecuador');
    await dialog.getByLabel('N.º de factura').fill(invoice);
    await dialog.getByLabel('Artículo').selectOption({ label: 'Conector RJ45 Cat 6 · RJ45-C6' });
    await dialog.getByLabel(/^Cantidad/).fill('50');
    await dialog.getByLabel('Costo unitario').fill('0.2');
    await dialog.getByRole('button', { name: 'Registrar entrada' }).click();
    await expect(page.getByText('Entrada registrada: se sumó al stock.')).toBeVisible();
    await page.getByRole('tab', { name: 'Movimientos' }).click();
    await expect(page.getByText(`Factura ${invoice} · Intcomex Ecuador`).first()).toBeVisible();
  });

  test('el técnico no ve el valor del stock ni puede ajustar, y presta y recibe una herramienta a su nombre', async ({ page }) => {
    await login(page, users.technician);
    await page.goto('/app/inventario/repuestos');
    await expect(page.getByRole('heading', { name: 'Inventario', level: 1 })).toBeVisible();
    await expect(page.getByText('Valor en stock (al costo)')).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Registrar entrada' })).toHaveCount(0);
    await expect(page.getByRole('button', { name: /Más acciones/ })).toHaveCount(0); // sin «Ajustar»

    await page.getByRole('tab', { name: /Mi kit/ }).click();
    await expect(page.getByText('Lo que uses en las visitas se descuenta de este kit, no de la bodega.')).toBeVisible();
    await shot(page, 'mi-kit-tecnico');

    await page.getByRole('tab', { name: /Herramientas/ }).click();
    await page.getByRole('button', { name: /Disponibles/ }).click();
    const row = page.getByRole('row').filter({ has: page.getByRole('button', { name: 'Prestar' }) }).first();
    const name = (await row.locator('b').first().innerText()).trim();
    await row.getByRole('button', { name: 'Prestar' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog.getByLabel('Técnico')).toBeDisabled();
    await dialog.getByRole('button', { name: 'Prestar' }).click();
    await expect(page.getByText('Herramienta prestada.')).toBeVisible();

    await page.getByRole('button', { name: /^Todas/ }).click();
    const lent = page.getByRole('row').filter({ hasText: name });
    await expect(lent.getByText('En campo')).toBeVisible();
    await lent.getByRole('button', { name: 'Recibir devolución' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Recibir' }).click();
    await expect(page.getByText('Devolución recibida.')).toBeVisible();
    await expect(page.getByRole('row').filter({ hasText: name }).getByText('Disponible')).toBeVisible();
  });
});

test.describe('Inventario de taller en móvil', () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test('el encabezado se apila y las herramientas se ven como tarjetas', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/inventario/repuestos');
    await expect(page.getByRole('heading', { name: 'Inventario', level: 1 })).toBeVisible();
    await shot(page, 'repuestos-390');
    // Sin desplazamiento horizontal de la página: solo la tabla se desplaza.
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
    await page.getByRole('tab', { name: /Herramientas/ }).click();
    await expect(page.getByRole('list', { name: 'Herramientas' }).getByRole('listitem').filter({ hasText: 'Multímetro Fluke 117' })).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
    await shot(page, 'herramientas-390');
  });
});

test.describe('Inventario en Configuración general', () => {
  test('el administrador ve las recetas y la opción de stock negativo', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/configuracion');
    await page.getByRole('link', { name: 'Importación, módulos e inventario' }).click();
    await page.getByRole('navigation', { name: 'Secciones de configuración' }).getByRole('button', { name: 'Inventario' }).click();
    await expect(page.getByRole('heading', { name: 'Recetas de consumo sugerido' })).toBeVisible();
    await expect(page.getByText('Mantenimiento preventivo de laptop')).toBeVisible();
    await expect(page.getByLabel('Permitir stock negativo')).not.toBeChecked();
    await shot(page, 'configuracion-inventario');
  });
});
