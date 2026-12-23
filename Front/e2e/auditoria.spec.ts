import { expect, test, type Page } from '@playwright/test';
import { login, users } from './support';

test.use({ serviceWorkers: 'block' });

const URL = '/plataforma/historial';
const LAYOUT = '**/api/perfil/tableros/auditoria';

async function open(page: Page): Promise<void> {
  await login(page, users.superadmin);
  await page.goto(URL);
  await expect(page.locator('nx-audit-history time').first()).toBeVisible();
}

const blocks = (page: Page) => page.locator('.grid > article').evaluateAll((list) => list.map((b) => b.getAttribute('aria-label')));

test('los indicadores filtran el historial y el detalle muestra la huella', async ({ page }) => {
  await open(page);
  await page.locator('.k').filter({ hasText: 'Intentos fallidos' }).click();
  const history = page.locator('nx-audit-history');
  await expect(history.getByRole('button', { name: /^Seguridad y roles/ })).toHaveAttribute('aria-pressed', 'true');
  await history.locator('.open').first().click();
  const detail = page.getByRole('dialog');
  await expect(detail.getByText('Íntegra')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(detail).toHaveCount(0);
});

test('distingue sin coincidencias de un registro vacío', async ({ page }) => {
  await open(page);
  const history = page.locator('nx-audit-history');
  await history.getByRole('searchbox').fill('no-existe-este-texto');
  await expect(history.getByText('Nada coincide con los filtros')).toBeVisible();
  await expect(history.locator('[title="Sin registros"]')).toHaveCount(0);
  await history.getByRole('button', { name: 'quita los filtros' }).click();
  await expect(history.locator('time').first()).toBeVisible();
  await page.route('**/api/plataforma/auditoria?*', (route) => route.fulfill({ json: { items: [], next: null, counts: {}, anyRecord: false } }));
  await page.getByRole('button', { name: '30 días' }).click();
  await expect(history.getByRole('alert').getByText('Todavía no hay ningún registro')).toBeVisible();
});

test('personalizar arrastra, oculta, cambia el ancho y pide guardar', async ({ page }, info) => {
  test.skip(info.project.name.includes('mobile') || (page.viewportSize()?.width ?? 0) < 900, 'El arrastre con mouse se prueba en escritorio.');
  // La disposición se simula para no cambiar la que tenga guardada el usuario.
  let saved: { order: string[]; hidden: string[]; widths: Record<string, number> } = { order: [], hidden: [], widths: {} };
  await page.route(LAYOUT, async (route) => {
    if (route.request().method() === 'GET') return route.fulfill({ json: saved });
    saved = route.request().method() === 'PUT' ? route.request().postDataJSON() : { order: [], hidden: [], widths: {} };
    return route.fulfill({ status: 204 });
  });
  await open(page);
  const original = await blocks(page);
  await page.getByRole('button', { name: 'Personalizar' }).click();
  await page.getByRole('button', { name: 'Ocultar Quién hizo cambios' }).click();
  await page.getByRole('toolbar', { name: 'Ajustar Seguridad' }).getByRole('button', { name: 'Ancho M' }).click();
  const grip = (await page.getByRole('article', { name: 'Por tipo de acción' }).locator('.grip').boundingBox())!;
  const target = (await page.getByRole('article', { name: 'Integridad del registro' }).boundingBox())!;
  await page.mouse.move(grip.x + 8, grip.y + 8);
  await page.mouse.down();
  await page.mouse.move(grip.x - 40, grip.y - 40, { steps: 5 });
  await page.mouse.move(target.x + 100, target.y + 100, { steps: 12 });
  await page.mouse.up();
  await expect.poll(() => saved.order.indexOf('cats') < saved.order.indexOf('integ')).toBe(true);
  expect(saved.hidden).toEqual(['who']);
  expect(saved.widths).toEqual({ sec: 6 });
  await page.reload();
  await expect.poll(async () => (await blocks(page))[1]).toBe('Por tipo de acción');
  await page.getByRole('button', { name: 'Personalizar' }).click();
  await page.getByRole('button', { name: 'Restaurar' }).click();
  await expect.poll(() => blocks(page)).toEqual(original);
});

test('en el teléfono no hay desplazamiento horizontal', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await open(page);
  const overflow = () => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(await overflow()).toBe(0);
  await page.locator('nx-audit-history .open').first().click();
  await expect(page.getByRole('dialog').getByText('Contexto')).toBeVisible();
  expect(await overflow()).toBe(0);
});
