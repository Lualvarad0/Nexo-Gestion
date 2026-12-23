import { expect, test } from '@playwright/test';
import { login, users } from './support';

test('un archivo de una versión anterior responde 404 y no index.html', async ({ request }) => {
  const response = await request.get('/chunk-VERSIONANTERIOR.js');
  expect(response.status()).toBe(404);
  const index = await request.get('/');
  expect(index.headers()['cache-control']).toContain('no-cache');
});

test('si una sección no se puede descargar (versión publicada nueva), la página se recarga sola', async ({ page }) => {
  await login(page, users.superadmin);
  await expect(page.getByRole('heading', { name: 'Panel de plataforma' })).toBeVisible();
  // Simula la pestaña vieja: la primera descarga de una sección falla como si el archivo ya no existiera.
  await page.route(/\/chunk-[^/]+\.js$/, (route) => route.fulfill({ status: 404, body: 'Not found' }), { times: 1 });
  await page.getByRole('link', { name: 'Auditoría', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Auditoría', exact: true })).toBeVisible({ timeout: 15000 });
});
