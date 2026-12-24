import { type APIResponse, type Page, expect, test } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { login, users, waitForEmail } from './support';

/**
 * Modo soporte: franja, salida, vencimiento, solo lectura y auditoría.
 * E2E_DB_CONTAINER es el contenedor de PostgreSQL del entorno: adelanta el vencimiento sin esperar una hora.
 */
const DB = process.env['E2E_DB_CONTAINER'];
const SHOTS = process.env['E2E_SHOTS'];
if (SHOTS) test.use({ deviceScaleFactor: 2 });
const strip = (page: Page) => page.getByRole('region', { name: 'Modo soporte' });
const seconds = async (page: Page) => {
  const parts = (await strip(page).getByRole('timer').innerText()).trim().split(':').map(Number);
  return parts.reduce((total, part) => total * 60 + part, 0);
};
const shot = async (page: Page, name: string) => {
  if (!SHOTS) return;
  await expect(page.getByText('Cargando el panel…')).toHaveCount(0);
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${SHOTS}/${name}.png` });
};

function expireIn(time: string): void {
  execFileSync('docker', ['exec', DB!, 'psql', '-U', 'nexo_owner', '-d', 'nexo', '-v', 'ON_ERROR_STOP=1', '-c',
    `with g as (update support_access_grants g set expires_at = now() + interval '${time}' from users u
      where u.id = g.platform_user_id and u.email = '${users.superadmin}' and g.ended_at is null returning g.id, g.expires_at)
     update user_sessions s set expires_at = g.expires_at from g where s.support_grant_id = g.id`]);
}

async function openDialog(page: Page, company = 'TecnoSur') {
  await page.goto('/plataforma/empresas');
  await page.getByRole('searchbox', { name: 'Buscar empresas' }).fill(company);
  await page.getByRole('button', { name: `Más acciones de ${company}`, exact: true }).click();
  await page.getByRole('menuitem', { name: 'Solicitar acceso de soporte' }).click();
  return page.getByRole('dialog');
}

async function enter(page: Page, reason: string): Promise<void> {
  const dialog = await openDialog(page);
  await dialog.getByLabel('Motivo').fill(reason);
  await dialog.getByLabel('Ticket de soporte').fill('#T-214');
  await dialog.getByRole('button', { name: 'Entrar como soporte' }).click();
  await expect(strip(page)).toBeVisible();
}

/** Token de la pestaña: se toma de una petición real de la app. */
async function supportToken(page: Page): Promise<string> {
  const request = page.waitForRequest((r) => r.url().includes('/api/') && !!r.headers()['authorization']);
  await page.reload();
  return (await request).headers()['authorization'];
}

test.beforeEach(async ({ page }) => {
  await login(page, users.superadmin);
  // Una corrida interrumpida puede dejar un acceso abierto.
  const token = await supportToken(page);
  if ((await (await page.request.get('/api/v1/auth/support', { headers: { authorization: token } })).json()).open) {
    const resumed = await page.request.post('/api/v1/auth/support/resume', { headers: { authorization: token } });
    await page.request.post('/api/v1/auth/support/end', { headers: { authorization: `Bearer ${(await resumed.json()).accessToken}` } });
  }
});

test('entra a TecnoSur, recarga, amplía y vuelve a Plataforma sin iniciar sesión', async ({ page, context }) => {
  await enter(page, 'No le llegan las órdenes a Marco Vélez');
  await expect(strip(page)).toContainText('Modo soporte en TecnoSur');
  await expect(strip(page)).toContainText('(superadministrador) · motivo: «No le llegan las órdenes a Marco Vélez» · #T-214');
  await expect(strip(page)).toContainText('Solo lectura');
  expect(await seconds(page)).toBeGreaterThan(3500);
  await page.waitForLoadState('networkidle');
  await shot(page, 'franja-1440');

  await page.reload();
  await expect(strip(page)).toBeVisible();
  const other = await context.newPage();
  await other.goto('/app/clientes');
  await expect(strip(other)).toBeVisible();

  // La franja sigue arriba al bajar por la página y no tapa la cabecera.
  await page.mouse.wheel(0, 900);
  await expect.poll(async () => (await strip(page).boundingBox())?.y).toBe(0);
  const bar = (await strip(page).boundingBox())!;
  expect((await page.locator('header').first().boundingBox())!.y).toBeGreaterThanOrEqual(bar.height - 1);

  const before = await seconds(page);
  await strip(page).getByRole('button', { name: '+15 min' }).click();
  await expect(page.getByText('Sesión ampliada 15 min · queda registrado')).toBeVisible();
  expect(await seconds(page)).toBeGreaterThan(before + 800);
  await expect.poll(() => seconds(other)).toBeGreaterThan(before + 800);

  await strip(page).getByRole('button', { name: 'Volver a Plataforma' }).click();
  const dialog = page.getByRole('dialog', { name: '¿Salir de TecnoSur?' });
  await expect(dialog).toContainText(/Duración: \d+ min \d+ s/);
  await expect(dialog).toContainText(/Acciones registradas: \d+ consultas · 0 cambios/);
  await shot(page, 'confirmacion-1440');
  await dialog.getByRole('button', { name: 'Seguir en soporte' }).click();
  await expect(strip(page)).toBeVisible();
  await strip(page).getByRole('button', { name: 'Volver a Plataforma' }).click();
  await dialog.getByRole('button', { name: 'Volver a Plataforma' }).click();
  await expect(page).toHaveURL(/plataforma\/panel/);
  await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible();
  await expect(page.getByText('Saliste de TecnoSur')).toBeVisible();
  await expect(other).toHaveURL(/plataforma\/panel/);
  await page.getByText('Sesión ampliada 15 min').locator('..').getByRole('button').click({ timeout: 1000 }).catch(() => undefined);
  await page.waitForLoadState('networkidle');
  await shot(page, 'plataforma-1440');
  await page.reload();
  await expect(page).toHaveURL(/plataforma\/panel/);
});

test('guardar con el token de soporte recibe 403', async ({ page }) => {
  await enter(page, 'Probar solo lectura');
  const headers = { authorization: await supportToken(page) };
  const attempts: APIResponse[] = [
    await page.request.post('/api/v1/customers', { headers, data: { name: 'No permitido' } }),
    await page.request.put('/api/v1/profile/notificaciones', { headers, data: {} }),
    await page.request.delete('/api/v1/customers/00000000-0000-0000-0000-000000000000', { headers }),
  ];
  for (const response of attempts) {
    expect(response.status()).toBe(403);
    expect((await response.json()).code).toBe('support.read_only');
  }
  await page.goto('/app/clientes/nuevo');
  await expect(page.getByRole('button', { name: /^Guardar/ })).toHaveCount(0);
  const writes: string[] = [];
  page.on('request', (r) => { if (r.url().includes('/api/') && !r.url().includes('/auth/') && r.method() !== 'GET') writes.push(r.url()); });
  await page.getByRole('button', { name: 'Modo solo lectura' }).last().click({ force: true });
  await expect(page.getByText('Modo solo lectura: no se pueden hacer cambios en soporte')).toBeVisible();
  expect(writes).toEqual([]);
  await shot(page, 'solo-lectura-1440');
});

test('«Cerrar sesión» en soporte no saca al superadministrador', async ({ page }) => {
  await enter(page, 'Cerrar sesión desde el menú');
  await page.getByRole('button', { name: /Menú de cuenta|Cuenta/ }).last().click();
  await page.getByRole('menuitem', { name: 'Cerrar sesión' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Volver a Plataforma' }).click();
  await expect(page).toHaveURL(/plataforma\/panel/);
  await page.goto('/app/inicio');
  await expect(page).toHaveURL(/plataforma\/panel/);
});

test('con una sesión abierta ofrece volver a ella', async ({ page }) => {
  await enter(page, 'Dejar la sesión abierta');
  await page.goBack();
  await expect(page).toHaveURL(/plataforma\/empresas/);
  await expect(strip(page)).toHaveCount(0);
  const dialog = await openDialog(page, 'Climatec Andina');
  await expect(dialog).toContainText('Ya tienes una sesión de soporte abierta');
  await dialog.getByRole('button', { name: 'Volver a TecnoSur' }).click();
  await expect(strip(page)).toContainText('Dejar la sesión abierta');
  await strip(page).getByRole('button', { name: 'Volver a Plataforma' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Volver a Plataforma' }).click();
  await expect(page).toHaveURL(/plataforma\/panel/);
});

test('al vencer regresa sola a Plataforma', async ({ page }) => {
  test.skip(!DB, 'Define E2E_DB_CONTAINER');
  await enter(page, 'Dejar vencer');
  expireIn('12 seconds');
  await page.reload();
  await expect(strip(page).getByRole('timer')).toHaveClass(/low/);
  await expect(page).toHaveURL(/plataforma\/panel/, { timeout: 25_000 });
  await expect(page.getByText('La sesión de soporte en TecnoSur terminó')).toBeVisible();
});

test('si también venció la de superadministrador, pide entrar una vez y vuelve a Plataforma', async ({ page, context }) => {
  test.skip(!DB, 'Define E2E_DB_CONTAINER');
  await enter(page, 'Dejar vencer las dos');
  await context.clearCookies({ name: 'nexo_refresh' });
  expireIn('10 seconds');
  await page.reload();
  await expect(page).toHaveURL(/ingresar\?volver=%2Fplataforma%2Fpanel/, { timeout: 25_000 });
  await expect(page.getByText('La sesión de soporte en TecnoSur terminó')).toBeVisible();
  const volver = new URL(page.url()).search;
  await login(page, users.superadmin, '/ingresar' + volver);
  await expect(page).toHaveURL(/plataforma\/panel/);
});

test('la auditoría y el propietario se enteran', async ({ page, browser, request }) => {
  await page.goto('/plataforma/historial');
  for (const phrase of [/entró como soporte en TecnoSur/, /amplió el acceso de soporte a TecnoSur/, /cerró el acceso de soporte a TecnoSur/])
    await expect(page.getByRole('button', { name: phrase }).first()).toBeVisible();
  if (DB) await expect(page.getByRole('button', { name: /dejó vencer el acceso de soporte a TecnoSur/ }).first()).toBeVisible();
  await enter(page, 'Aviso rojo');
  await page.goto('/plataforma/historial');
  await expect(page.getByRole('region', { name: 'Sesión de soporte abierta' })).toContainText('Aviso rojo');
  await page.goto('/app/inicio');
  await strip(page).getByRole('button', { name: 'Volver a Plataforma' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Volver a Plataforma' }).click();
  await expect(page).toHaveURL(/plataforma\/panel/);

  expect((await waitForEmail(request, users.owner)).Subject).toContain('Soporte salió de TecnoSur');
  const owner = await (await browser.newContext()).newPage();
  await login(owner, users.owner);
  await owner.getByRole('button', { name: /[Pp]endientes|[Nn]otificaciones/ }).first().click();
  await expect(owner.getByText('Soporte salió de tu espacio').first()).toBeVisible();
  await owner.context().close();
});

test('en el teléfono la franja conserva los datos y los botones', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/plataforma/empresas');
  const token = await supportToken(page);
  const companies = await (await page.request.get('/api/v1/platform/companies?search=tecnosur', { headers: { authorization: token } })).json();
  await page.request.post(`/api/v1/platform/companies/${companies.find((c: { name: string }) => c.name === 'TecnoSur').id}/support-access`, {
    headers: { authorization: token }, data: { reason: 'No le llegan las órdenes a Marco Vélez', ticket: '#T-214' },
  });
  await page.goto('/app/inicio');
  await expect(strip(page)).toContainText('Solo lectura');
  await expect(strip(page).getByRole('button', { name: '+15 min' })).toBeInViewport({ ratio: 1 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
  await page.waitForLoadState('networkidle');
  await shot(page, 'franja-390');
  await strip(page).getByRole('button', { name: 'Volver a Plataforma' }).click();
  await expect(page.getByRole('dialog')).toContainText('Acciones registradas');
  await shot(page, 'confirmacion-390');
  await page.getByRole('dialog').getByRole('button', { name: 'Volver a Plataforma' }).click();
  await expect(page).toHaveURL(/plataforma\/panel/);
  await page.waitForLoadState('networkidle');
  await shot(page, 'plataforma-390');
});
