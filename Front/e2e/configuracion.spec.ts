import { Page, expect, test } from '@playwright/test';
import { mkdirSync } from 'node:fs';
import { MAILPIT, login, seedPassword, users } from './support';

// La recarga de la página pasa por el service worker; sin él, lo que se intercepta es lo que se ve.
test.use({ serviceWorkers: 'block' });

const SHOTS = process.env['E2E_SHOTS'];
const HOME = '/plataforma/configuracion';

const SECTIONS = {
  general: 'General', correo: 'Correo saliente', marca: 'Marca', integraciones: 'Integraciones', seguridad: 'Acceso y seguridad', soporte: 'Modo soporte', servidor: 'Servidor y costos',
  dominio: 'Dominio y HTTPS', 'base-de-datos': 'Base de datos', copias: 'Copias y retención', versiones: 'Versiones', avisos: 'Mis avisos', preferencias: 'Mis preferencias',
};

async function shoot(page: Page, name: string): Promise<void> {
  for (const [label, width, height] of [['1440', 1440, 900], ['390', 390, 844]] as const) {
    await page.setViewportSize({ width, height });
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), { timeout: 3000, message: `${name} a ${label} px se desborda` }).toBeLessThanOrEqual(0);
    if (!SHOTS) continue;
    mkdirSync(SHOTS, { recursive: true });
    await page.setViewportSize({ width, height: Math.max(height, await page.evaluate(() => document.documentElement.scrollHeight)) });
    await page.waitForTimeout(400);
    await page.screenshot({ path: `${SHOTS}/${name}-${label}.png` });
  }
  await page.setViewportSize({ width: 1440, height: 900 });
}

const bar = (page: Page) => page.getByRole('region', { name: 'Cambios sin guardar' });

async function save(page: Page, password = seedPassword()): Promise<void> {
  await bar(page).getByRole('button', { name: 'Guardar' }).click();
  const dialog = page.getByRole('dialog', { name: 'Guardar cambios' }).last();
  await dialog.getByLabel('Tu contraseña', { exact: true }).fill(password);
  await dialog.getByRole('button', { name: 'Guardar' }).click();
  // La barra desaparece solo cuando el servidor ya guardó; el aviso de un guardado anterior puede seguir en pantalla.
  if (password === seedPassword()) await expect(bar(page)).toHaveCount(0);
}

test.beforeEach(async ({ page }) => {
  await login(page, users.superadmin);
});

test('se entra por el menú de la cuenta, con teclado y con Ctrl+,', async ({ page }) => {
  await expect(page.locator('nx-platform-sidebar nav').getByText('Configuración')).toHaveCount(0);
  const account = page.getByRole('button', { name: 'Menú de cuenta' });
  await account.focus();
  await page.keyboard.press('Enter');
  const menu = page.getByRole('menu', { name: 'Cuenta' });
  await expect(menu.getByRole('menuitem')).toHaveText([/Mi perfil/, /Configuración/, /Ayuda/, /Cerrar sesión/]);
  await page.keyboard.press('Escape');
  await expect(menu).toBeHidden();
  await expect(account).toBeFocused();
  await page.keyboard.press('Enter');
  await page.keyboard.press('ArrowDown');
  await expect(menu.getByRole('menuitem', { name: /Configuración/ })).toBeFocused();
  if (SHOTS) { mkdirSync(SHOTS, { recursive: true }); await page.waitForTimeout(400); await page.screenshot({ path: `${SHOTS}/00-menu-cuenta-1440.png` }); }
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(new RegExp(HOME + '$'));

  await page.goto('/plataforma/panel');
  await expect(page.getByRole('button', { name: 'Menú de cuenta' })).toBeVisible();
  await page.keyboard.press('Control+,');
  await expect(page).toHaveURL(new RegExp(HOME + '$'));

  await page.getByRole('button', { name: 'Menú de cuenta' }).click();
  await page.getByRole('menuitem', { name: 'Ayuda' }).click();
  await expect(page.getByRole('dialog', { name: 'Ayuda' }).last()).toContainText('Ctrl ,');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toHaveCount(0);
});

test('la portada tiene 13 apartados en 4 grupos, sus avisos y un buscador', async ({ page }) => {
  await page.goto(HOME);
  const cards = page.locator('.hgrid a.card');
  await expect(cards).toHaveCount(13);
  await expect(page.locator('.hg h2')).toHaveText(['Plataforma', 'Seguridad', 'Servidor (AWS)', 'Para ti']);
  await expect(page.locator('.legend .wh')).toHaveCount(4);
  await expect(page.locator('a.card', { hasText: 'Copias y retención' }).locator('.wh.a').first()).toBeVisible();
  await shoot(page, '01-portada');

  const search = page.getByRole('searchbox', { name: 'Buscar un ajuste' });
  await search.fill('dkim');
  await expect(cards).toHaveCount(1);
  await expect(cards).toContainText('Correo saliente');
  await search.fill('nada de esto');
  await expect(page.getByText('Ningún ajuste coincide')).toBeVisible();

  // Desde un apartado, buscar vuelve a la portada sin perder lo escrito.
  await page.goto(HOME + '/marca');
  await search.pressSequentially('certif');
  await expect(page).toHaveURL(new RegExp(HOME + '$'));
  await expect(search).toHaveValue('certif');
  await search.fill('caddy');
  await expect(cards).toHaveText([/Dominio y HTTPS/]);
});

test('cada apartado abre en su dirección, con migas y sin desbordarse', async ({ page }) => {
  test.setTimeout(240_000);
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('response', (r) => { if (r.status() >= 500) errors.push(`${r.status()} ${r.url()}`); });
  let index = 2;
  for (const [slug, title] of Object.entries(SECTIONS)) {
    await page.goto(`${HOME}/${slug}`);
    await expect(page.getByRole('navigation', { name: 'Ruta de navegación' })).toHaveText(new RegExp(`Configuración\\s*›\\s*${title}`));
    await expect(page.getByRole('navigation', { name: 'Apartados de Configuración' }).getByRole('link', { name: title })).toHaveAttribute('aria-current', 'page');
    await expect(page).toHaveTitle(`${title} · Nexo Gestión`);
    await expect(page.locator('.cd .load')).toHaveCount(0);
    await page.waitForLoadState('networkidle');
    await shoot(page, `${String(index++).padStart(2, '0')}-${slug}`);
  }
  expect(errors).toEqual([]);
  await page.goto(`${HOME}/inventado`);
  await expect(page).toHaveURL(new RegExp(HOME + '$'));
});

test('guardar pide la contraseña, avisa antes de salir y queda en Auditoría', async ({ page }) => {
  await page.goto(`${HOME}/preferencias`);
  await page.getByRole('switch', { name: 'Vista compacta' }).click();
  await expect(bar(page)).toContainText('1 cambio sin guardar');
  await page.getByRole('navigation', { name: 'Apartados de Configuración' }).getByRole('link', { name: 'Marca' }).click();
  await page.getByRole('button', { name: 'Seguir editando' }).click();
  await expect(page).toHaveURL(/preferencias$/);
  await save(page, 'no-es-la-clave');
  await expect(page.getByRole('dialog', { name: 'Guardar cambios' }).last().getByRole('alert')).toBeVisible();
  await page.keyboard.press('Escape');
  await bar(page).getByRole('button', { name: 'Descartar' }).click();
  await expect(bar(page)).toHaveCount(0);

  await page.goto(`${HOME}/general`);
  const phone = page.getByLabel('WhatsApp de soporte');
  await phone.fill('099 123 4567');
  if (SHOTS) await page.screenshot({ path: `${SHOTS}/15-cambios-sin-guardar-1440.png` });
  await save(page);
  await expect(page.getByText('Configuración guardada').last()).toBeVisible();
  await expect(phone).toHaveValue('991234567');
  await page.goto('/plataforma/historial');
  await expect(page.locator('.ev li').first()).toContainText('General');
  await page.goto(`${HOME}/general`);
  await phone.fill('');
  await save(page);
  await expect(page.getByText('Configuración guardada').last()).toBeVisible();
});

test('el correo avisa del puerto 25, prueba el envío y no devuelve la clave', async ({ page, request }) => {
  const secret = 'clave-de-prueba-7788';
  const bodies: string[] = [];
  page.on('response', async (r) => { if (r.url().includes('/platform/settings')) bodies.push(await r.text().catch(() => '')); });
  await page.goto(`${HOME}/correo`);
  await expect(page.getByText('Los correos no le llegan a nadie.')).toBeVisible();
  await page.getByRole('button', { name: 'Enviarme un correo de prueba' }).click();
  await expect(page.locator('.out')).not.toHaveClass(/bad/);
  const found = await (await request.get(`${MAILPIT}/api/v1/search`, { params: { query: `to:"${users.superadmin}"` } })).json() as { messages: unknown[] };
  expect(found.messages.length).toBeGreaterThan(0);

  await page.getByLabel('Proveedor').selectOption('brevo');
  await expect(page.getByLabel('Servidor', { exact: true })).toHaveValue('smtp-relay.brevo.com');
  await page.getByLabel('Puerto').fill('25');
  await expect(page.getByText('AWS bloquea el puerto 25.')).toBeVisible();
  await page.getByRole('button', { name: 'Usar 587 con STARTTLS' }).click();
  await expect(page.getByLabel('Puerto')).toHaveValue('587');
  await page.getByRole('textbox', { name: 'Usuario' }).fill('usuario@ejemplo.test');
  await page.getByLabel('Contraseña o clave').fill(secret);
  await page.getByLabel('Correo del remitente').fill('no-responder@ejemplo.test');
  await save(page);
  await expect(page.getByText('Configuración guardada').last()).toBeVisible();
  await expect(page.getByLabel('Contraseña o clave')).toHaveValue('');
  await page.reload();
  await expect(page.getByText(/Guardada: .*7788/)).toBeVisible();
  expect(bodies.join('')).not.toContain(secret);

  await page.getByRole('button', { name: 'Volver a los valores del servidor' }).click();
  const dialog = page.getByRole('dialog', { name: 'Volver a los valores del servidor' }).last();
  await dialog.getByLabel('Tu contraseña', { exact: true }).fill(seedPassword());
  await dialog.getByRole('button', { name: 'Volver al servidor' }).click();
  await expect(page.getByText('Los correos no le llegan a nadie.')).toBeVisible();
});

test('la marca llega a la pantalla de acceso y a los correos', async ({ page, browser }) => {
  await page.goto(`${HOME}/marca`);
  const reset = async () => {
    await page.getByRole('radio', { name: 'Azul Nexo' }).click();
    await page.getByRole('button', { name: 'Quitar' }).click();
    const credit = page.getByRole('switch', { name: /Desarrollado por/ });
    if ((await credit.getAttribute('aria-checked')) === 'false') await credit.click();
    await save(page);
    await expect(page.getByText('Configuración guardada').last()).toBeVisible();
  };
  const logo = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64"><rect width="64" height="64" fill="#0d9488"/><circle cx="32" cy="32" r="18" fill="#fff"/></svg>';
  await page.locator('input[type=file]').setInputFiles({ name: 'ancho.svg', mimeType: 'image/svg+xml', buffer: Buffer.from(logo.replace('width="64" height="64"><rect', 'width="128" height="64"><rect')) });
  await expect(page.getByText('El logo debe ser cuadrado.')).toBeVisible();
  await page.locator('input[type=file]').setInputFiles({ name: 'logo.svg', mimeType: 'image/svg+xml', buffer: Buffer.from(logo) });
  await expect(page.getByRole('img', { name: 'Logo actual' })).toBeVisible();
  await page.getByRole('radio', { name: 'Verde azulado' }).click();
  await page.getByRole('switch', { name: /Desarrollado por/ }).click();
  await save(page);
  await expect(page.getByText('Configuración guardada').last()).toBeVisible();
  try {
    const guest = await (await browser.newContext()).newPage();
    await guest.goto('/ingresar');
    await expect(guest.locator('.login-brand img')).toHaveAttribute('src', /^data:image\/png/);
    await expect(guest.getByText('Desarrollado por')).toHaveCount(0);
    await expect(guest.getByRole('button', { name: 'Ingresar' })).toBeVisible();
    if (SHOTS) await guest.screenshot({ path: `${SHOTS}/16-acceso-con-marca-1440.png` });
    await guest.context().close();
  } finally { await reset(); }
});

test('entrar como soporte usa la duración y los motivos configurados', async ({ page }) => {
  await page.goto(`${HOME}/soporte`);
  await expect(page.getByRole('switch', { name: 'Siempre en solo lectura' })).toBeDisabled();
  await page.getByLabel('Duración por defecto').selectOption({ label: '2 h' });
  await page.getByRole('button', { name: 'Agregar' }).click();
  await page.getByRole('textbox', { name: 'Agregar' }).fill('Revisar una caja');
  await page.keyboard.press('Enter');
  await save(page);
  await expect(page.getByText('Configuración guardada').last()).toBeVisible();
  try {
    await page.goto('/plataforma/empresas');
    await page.getByRole('button', { name: /Más acciones|Acciones/ }).first().click();
    await page.getByRole('menuitem', { name: /soporte/i }).click();
    const dialog = page.getByRole('dialog', { name: 'Entrar como soporte' }).last();
    await expect(dialog).toContainText('2 horas');
    await dialog.getByRole('button', { name: 'Revisar una caja' }).click();
    await expect(dialog.getByRole('textbox', { name: 'Motivo' })).toHaveValue('Revisar una caja');
  } finally {
    await page.goto(`${HOME}/soporte`);
    await page.getByLabel('Duración por defecto').selectOption({ label: '1 h' });
    await page.getByRole('button', { name: 'Quitar Revisar una caja' }).click();
    await save(page);
  }
});

test('un propietario no entra a Configuración de la plataforma', async ({ browser }) => {
  const page = await (await browser.newContext()).newPage();
  await login(page, users.owner);
  await page.goto(HOME);
  await expect(page).not.toHaveURL(/plataforma\/configuracion/);
  await page.context().close();
});
