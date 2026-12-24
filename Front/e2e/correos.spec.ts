import { mkdirSync } from 'node:fs';
import { Page, expect, test } from '@playwright/test';
import { login, users, waitForEmail } from './support';

// Las respuestas simuladas no pasan por el service worker.
test.use({ serviceWorkers: 'block' });

const SHOTS = process.env['E2E_SHOTS'];

async function shoot(page: Page, name: string, full = true): Promise<void> {
  for (const [label, width, height] of [['1440', 1440, 900], ['390', 390, 844]] as const) {
    await page.setViewportSize({ width, height });
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), { timeout: 3000 }).toBeLessThanOrEqual(0);
    if (!SHOTS) continue;
    mkdirSync(SHOTS, { recursive: true });
    if (full) await page.setViewportSize({ width, height: Math.max(height, await page.evaluate(() => document.documentElement.scrollHeight)) });
    await page.waitForTimeout(500);
    await page.screenshot({ path: `${SHOTS}/${name}-${label}.png` });
  }
  await page.setViewportSize({ width: 1440, height: 900 });
}

const mail = (page: Page) => page.frameLocator('iframe[title="Vista previa del correo"]');

test.beforeEach(async ({ page }) => {
  await login(page, users.superadmin);
  await page.goto('/plataforma/correos');
  await expect(page.getByRole('heading', { name: 'Correos y mensajes' })).toBeVisible();
});

/** Deja la plantilla como estaba para que la prueba se pueda repetir. */
async function backToOriginal(page: Page): Promise<void> {
  await page.getByRole('button', { name: 'Texto original' }).click();
  await expect(page.getByText(/texto original/i).last()).toBeVisible();
  const save = page.getByRole('button', { name: 'Guardar', exact: true });
  if (await save.isEnabled()) { await save.click(); await expect(page.getByText('Cambios sin guardar')).toBeHidden(); }
}

test('edita una plantilla, inserta un dato en el cursor, guarda y restaura', async ({ page }) => {
  test.setTimeout(90_000);
  const save = page.getByRole('button', { name: 'Guardar', exact: true });
  await expect(page.getByRole('navigation', { name: 'Plantillas de correo' }).getByRole('button')).toHaveCount(13);
  await backToOriginal(page);
  await expect(save).toBeDisabled();
  await expect(mail(page).getByText('Hernán').first()).toBeVisible();
  await shoot(page, '9-editor');

  const subject = page.getByLabel('Asunto', { exact: true });
  await subject.fill('Hola , entra a Nexo');
  await subject.evaluate((e: HTMLInputElement) => e.setSelectionRange(5, 5));
  await page.getByRole('button', { name: '{{nombre}}', exact: true }).click();
  await expect(subject).toHaveValue('Hola {{nombre}}, entra a Nexo');
  await expect(page.locator('.mailrow .sj')).toContainText('Hola Hernán, entra a Nexo');
  await expect(page.locator('.mailrow .sj mark')).toHaveText('Hernán');
  await expect(page.getByText('Cambios sin guardar')).toBeVisible();

  // Con cambios pendientes pregunta antes de cambiar de plantilla o de salir.
  await page.getByRole('navigation', { name: 'Plantillas de correo' }).getByRole('button', { name: /Bienvenida/ }).click();
  await page.getByRole('button', { name: 'Seguir editando' }).click();
  await expect(subject).toHaveValue('Hola {{nombre}}, entra a Nexo');
  await page.getByRole('link', { name: 'Auditoría' }).first().click();
  await page.getByRole('button', { name: 'Seguir editando' }).click();
  await expect(page).toHaveURL(/correos/);

  await save.click();
  await expect(page.getByText('Plantilla guardada · los próximos envíos usan este texto')).toBeVisible();
  await expect(page.getByText(/Guardado · editado por/)).toBeVisible();

  await page.getByRole('button', { name: 'Versiones' }).click();
  await expect(page.getByText(/· actual/)).toBeVisible();
  const box = (await page.getByRole('dialog').boundingBox())!;
  expect(Math.abs(box.x + box.width / 2 - 720)).toBeLessThan(12);
  await shoot(page, '11-versiones', false);
  await page.getByRole('button', { name: 'Restaurar la versión 1', exact: true }).click();
  await expect(subject).toHaveValue('Te invitaron a {{empresa}} en Nexo Gestión');
});

test('no deja guardar datos desconocidos ni un correo sin botón, y no ejecuta HTML', async ({ page }) => {
  const save = page.getByRole('button', { name: 'Guardar', exact: true });
  const body = page.getByLabel('Mensaje', { exact: true });
  const original = await body.inputValue();
  await body.fill('Hola {{nombre}}, tu clave es {{clave}} <img src=x onerror=alert(1)>');
  await expect(page.locator('.review .error').first()).toContainText('clave');
  await expect(save).toBeDisabled();
  await expect(mail(page).getByText('<img src=x onerror=alert(1)>')).toBeVisible();
  await expect(mail(page).locator('img[src="x"]')).toHaveCount(0);
  await shoot(page, '10-editor-errores');
  await body.fill(original);
  await page.getByLabel('Texto del botón').fill('');
  await expect(page.locator('.review .error').first()).toContainText(/botón/i);
  await expect(save).toBeDisabled();
});

test('la prueba llega con datos de ejemplo y enlaces que no activan nada', async ({ page, request }) => {
  const to = `prueba-${Date.now().toString(36)}@ejemplo.test`;
  await page.getByRole('button', { name: 'Enviarme una prueba' }).click();
  await page.getByLabel('Enviar a').fill(to);
  await shoot(page, '12-prueba', false);
  await page.getByRole('button', { name: 'Enviar', exact: true }).click();
  await expect(page.getByText(/Prueba enviada/)).toBeVisible();
  const received = await waitForEmail(request, to);
  expect(received.Subject).toContain('[Prueba]');
  expect(received.HTML).toContain('/activar/enlace-de-prueba');
  expect(received.HTML).not.toContain('{{');
  await page.context().clearCookies();
  await page.goto('/activar/enlace-de-prueba');
  await expect(page.getByLabel('Contraseña', { exact: true })).toHaveCount(0);
});

test('avisa si Producción usa Mailpit y muestra el correo en tamaño celular', async ({ page }) => {
  await page.route('**/api/v1/platform/email-templates', async (route) => {
    const response = await route.fetch();
    const data = await response.json();
    await route.fulfill({ response, json: { ...data, server: { ...data.server, production: true, test: true } } });
  });
  await page.reload();
  await expect(page.getByText('Los correos no están saliendo.')).toBeVisible();
  await page.getByRole('button', { name: 'Celular' }).click();
  await expect(page.locator('.screen.mobile')).toBeVisible();
  await shoot(page, '13-aviso-produccion');
  await page.getByRole('button', { name: 'Configurar servidor' }).click();
  await expect(page.getByText('EMAIL_HOST')).toBeVisible();
});
