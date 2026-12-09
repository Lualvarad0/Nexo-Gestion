import { expect, test } from '@playwright/test';
import { login, openWorkspace, seedPassword, users } from './support';

test.describe('Criterios de aceptación', () => {
  test('la gerente crea un producto en TecnoSur y no lo ve en Climatec Andina', async ({ page }) => {
    const code = `E2E-${Date.now().toString(36).toUpperCase()}`;
    await login(page, users.manager);
    await openWorkspace(page, 'TecnoSur');

    await page.goto('/app/inventario/catalogo');
    await page.getByRole('button', { name: 'Nuevo producto' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Código').fill(code);
    await dialog.getByLabel('Nombre').fill('Producto de prueba e2e');
    await dialog.getByLabel('Categoría').fill('Accesorios');
    await dialog.getByLabel('Proveedor').fill('Tecnomega');
    await dialog.getByLabel('Precio de contado (USD)').fill('100');
    await expect(dialog.getByText('$106,00')).toBeVisible();
    await dialog.getByRole('button', { name: 'Guardar producto' }).click();
    await page.getByLabel('Buscar').fill(code);
    await expect(page.getByRole('cell', { name: code })).toBeVisible();

    await openWorkspace(page, 'Climatec Andina');
    await page.goto('/app/inventario/catalogo');
    await page.getByLabel('Buscar').fill(code);
    await expect(page.getByText('No hay productos con estos filtros')).toBeVisible();
  });

  test('el técnico no ve el catálogo y la ruta muestra «No tienes acceso»', async ({ page }) => {
    await login(page, users.technician);
    const menu = page.getByRole('navigation', { name: 'Menú principal' }).or(page.locator('aside nav'));
    await expect(menu.getByRole('link', { name: 'Servicio técnico' })).toBeVisible();
    await expect(menu.getByRole('link', { name: 'Stock' })).toHaveCount(0);

    await page.goto('/app/inventario');
    await expect(page).toHaveURL(/inventario\/repuestos/);
    await expect(page.getByRole('link', { name: 'Catálogo de productos' })).toHaveCount(0);

    await page.goto('/app/inventario/catalogo');
    await expect(page.getByText('No tienes acceso')).toBeVisible();

  });

  test('la API responde 403 al técnico en el catálogo', async ({ request }) => {
    const login = await request.post('/api/v1/auth/login', {
      headers: { 'X-Client-Type': 'mobile' },
      data: { email: users.technician, password: seedPassword() },
    });
    expect(login.ok()).toBeTruthy();
    const { accessToken } = (await login.json()) as { accessToken: string };
    const catalog = await request.get('/api/v1/catalog/products', { headers: { Authorization: "Bearer " + accessToken } });
    expect(catalog.status()).toBe(403);
    const service = await request.get('/api/v1/service/summary', { headers: { Authorization: "Bearer " + accessToken } });
    expect(service.status()).toBe(200);
  });
});
