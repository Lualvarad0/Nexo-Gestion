import { mkdirSync } from 'node:fs';
import { APIRequestContext, Page, expect, test } from '@playwright/test';
import { MAILPIT, seedPassword, users, waitForEmail } from './support';

const API = (process.env['E2E_BASE_URL'] ?? 'http://localhost:8080') + '/api/v1';
const SHOTS = process.env['E2E_SHOTS'];
const SIZES = [{ name: '1440', width: 1440, height: 900 }, { name: '390', width: 390, height: 844 }] as const;

/** Un RUC de sociedad con dígito verificador correcto. */
const RUC = '0992874562001';

async function platform(request: APIRequestContext) {
  const headers = { 'X-Client-Type': 'mobile' };
  const login = await request.post(`${API}/auth/login`, { headers, data: { email: users.superadmin, password: seedPassword() } });
  expect(login.ok()).toBeTruthy();
  return { ...headers, Authorization: `Bearer ${((await login.json()) as { accessToken: string }).accessToken}` };
}

/** Crea una empresa e invita a su propietario por la API. Devuelve la ruta del enlace que llegó al correo. */
async function invite(request: APIRequestContext) {
  const suffix = Date.now().toString(36) + Math.floor(Math.random() * 1000);
  const email = `hernan-${suffix}@ejemplo.test`;
  const headers = await platform(request);
  const created = await request.post(`${API}/platform/companies`, { headers, data: {
    name: `TecnoSur ${suffix}`, legalName: `TecnoSur ${suffix} S.A.S.`, contactName: 'Hernán Mendoza Ruiz', contactEmail: email, country: 'Ecuador',
    inventoryMode: 'OwnLocations', slug: `ws-tecnosur-${suffix}`, plan: 'Professional', activity: 'TechnicalService',
  } });
  expect(created.ok(), await created.text()).toBeTruthy();
  const { id } = (await created.json()) as { id: string };
  const send = async () => {
    const sent = await request.post(`${API}/platform/companies/${id}/owner-invitation`, { headers, data: { fullName: 'Hernán Mendoza Ruiz', email, role: 'CompanyOwner', message: null } });
    expect(sent.ok(), await sent.text()).toBeTruthy();
  };
  await send();
  const mail = await waitForEmail(request, email);
  return { id, email, company: `TecnoSur ${suffix}`, mail, headers, send, path: activationPath(mail.HTML) };
}

function activationPath(html: string): string {
  const link = /href="(http[^"]+\/activar\/[^"]+)"/.exec(html)?.[1];
  expect(link).toBeTruthy();
  return new URL(link!).pathname;
}

async function noHorizontalScroll(page: Page): Promise<void> {
  // Al cambiar el ancho, el menú tarda un instante en recolocarse.
  await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), { timeout: 3000 }).toBeLessThanOrEqual(0);
}

/** Comprueba los dos anchos y, si se define E2E_SHOTS, guarda las capturas. */
async function shoot(page: Page, name: string): Promise<void> {
  for (const size of SIZES) {
    await page.setViewportSize(size);
    await noHorizontalScroll(page);
    if (SHOTS) {
      mkdirSync(SHOTS, { recursive: true });
      // La ventana crece hasta el alto del contenido para que el panel lateral salga completo.
      const height = await page.evaluate(() => document.documentElement.scrollHeight);
      await page.setViewportSize({ width: size.width, height: Math.max(size.height, height) });
      await page.waitForTimeout(400);
      await page.screenshot({ path: `${SHOTS}/${name}-${size.name}.png` });
    }
  }
  await page.setViewportSize(SIZES[0]);
}

async function fillAccount(page: Page, password: string): Promise<void> {
  await page.getByLabel('Celular').fill('0998123456');
  await page.getByLabel('Contraseña', { exact: true }).fill(password);
  await page.getByLabel('Repite la contraseña').fill(password);
  await page.getByRole('checkbox').check();
}

test('el propietario activa su cuenta, revisa la empresa, elige sus avisos y ve los primeros pasos', async ({ page, request }) => {
  test.setTimeout(150_000);
  const invitation = await invite(request);
  expect(invitation.mail.Subject).toBe(`Te invitaron a ${invitation.company} en Nexo Gestión`);
  expect(invitation.mail.Text).toContain('/activar/');

  await page.goto(`${MAILPIT}/view/${invitation.mail.ID}.html`);
  await shoot(page, '1-correo');

  // Paso 1
  await page.goto(invitation.path);
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  const next = page.getByRole('button', { name: 'Continuar' });
  await expect(next).toBeDisabled();
  await fillAccount(page, 'corta');
  await expect(next).toBeDisabled();
  await fillAccount(page, seedPassword());
  await expect(next).toBeEnabled();
  await shoot(page, '2-cuenta');
  await next.click();

  // Paso 2
  await expect(page).toHaveURL(/bienvenida\/empresa/);
  await expect(page.getByLabel('Nombre comercial')).toHaveValue(invitation.company);
  await page.getByLabel('RUC').fill('09928745');
  await expect(page.getByText('Faltan 5 dígitos')).toBeVisible();
  await expect(next).toBeDisabled();
  await page.getByLabel('RUC').fill(RUC);
  await page.getByLabel('Ciudad').fill('Guayaquil');
  await page.getByLabel('Teléfono de la empresa').fill('04 256 7890');
  await page.getByLabel('Dirección').fill('Av. 9 de Octubre 1203 y Escobedo');
  await page.getByLabel('Tamaño de recibo').selectOption('a4');
  await expect(next).toBeEnabled();
  await shoot(page, '3-empresa');
  await next.click();

  // Paso 3
  await expect(page).toHaveURL(/bienvenida\/avisos/);
  await expect(page.getByRole('switch', { name: 'En Nexo, siempre activo' })).toBeDisabled();
  await expect(page.getByRole('switch', { name: 'WhatsApp' })).toBeDisabled();
  await expect(page.getByRole('checkbox', { name: 'Tu plan y facturación · Correo' })).toBeDisabled();
  await page.getByRole('checkbox', { name: 'Decisiones pendientes · Correo' }).check();
  await shoot(page, '4-avisos');
  await page.getByRole('button', { name: 'Entrar a Nexo' }).click();

  // Inicio
  await expect(page).toHaveURL(/app\/inicio/);
  await expect(page.getByRole('heading', { name: `¡Listo, Hernán! Ya estás en ${invitation.company}` })).toBeVisible();
  await expect(page.getByText('2 de 6 · te faltan unos 12 min')).toBeVisible();
  await shoot(page, '6-inicio');
  await page.getByRole('button', { name: 'Ocultar por ahora' }).click();
  await expect(page.getByRole('heading', { name: 'Primeros pasos' })).toBeHidden();
  await page.goto('/app/soporte');
  await expect(page.getByRole('heading', { name: 'Primeros pasos' })).toBeVisible();
  await noHorizontalScroll(page);

  // Lo elegido se conserva en Mi perfil.
  await page.goto('/app/perfil/notificaciones');
  await expect(page.getByRole('checkbox', { name: 'Decisiones pendientes · Correo' })).toBeChecked();
  await shoot(page, '7-perfil-notificaciones');

  // El enlace es de un solo uso.
  await page.context().clearCookies();
  await page.goto(invitation.path);
  await expect(page.getByRole('heading', { level: 1 })).toContainText(/ya/i);
});

test('un enlace reemplazado o inventado no sirve y permite pedir otro', async ({ page, request }) => {
  const invitation = await invite(request);
  await invitation.send();
  await page.goto(invitation.path);
  await expect(page.getByRole('button', { name: 'Continuar' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Pedir un enlace nuevo' })).toBeVisible();
  await page.goto('/activar/no-existe');
  await expect(page.getByLabel('Contraseña', { exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Pedir un enlace nuevo' })).toBeVisible();
  await page.setViewportSize(SIZES[1]);
  await noHorizontalScroll(page);
});

test('un enlace vencido se explica y la solicitud se confirma sin revelar datos', async ({ page, request }) => {
  const invitation = await invite(request);
  // El vencimiento real se prueba en el servidor; aquí se simula su respuesta para revisar la pantalla.
  await page.route('**/api/v1/auth/invitations/open', (route) =>
    route.fulfill({ json: { state: 'Expired', supportEmail: 'soporte@nexogestion.app', invitation: null } }));
  await page.goto(invitation.path);
  await expect(page.getByRole('heading', { level: 1 })).toContainText('venció');
  await shoot(page, '5-enlace-vencido');
  await page.getByRole('button', { name: 'Pedir un enlace nuevo' }).click();
  await expect(page.getByText(invitation.email)).toHaveCount(0);
  await shoot(page, '5-enlace-pedido');
});

test('un colaborador salta el paso de la empresa', async ({ page, browser, request }) => {
  test.setTimeout(90_000);
  const invitation = await invite(request);
  await page.goto(invitation.path);
  await fillAccount(page, seedPassword());
  await page.getByRole('button', { name: 'Continuar' }).click();
  await expect(page).toHaveURL(/bienvenida\/empresa/);

  const email = `marta-${Date.now().toString(36)}@ejemplo.test`;
  const headers = { 'X-Client-Type': 'mobile' };
  const login = await request.post(`${API}/auth/login`, { headers, data: { email: invitation.email, password: seedPassword() } });
  const owner = { ...headers, Authorization: `Bearer ${((await login.json()) as { accessToken: string }).accessToken}` };
  const { branches } = (await (await request.get(`${API}/team/options`, { headers: owner })).json()) as { branches: { id: string }[] };
  const sent = await request.post(`${API}/team/invitations`, { headers: owner, data: { emails: [email], role: 'Technician', branchIds: [branches[0].id] } });
  expect(sent.ok(), await sent.text()).toBeTruthy();

  const context = await browser.newContext({ viewport: { width: 390, height: 844 } });
  const guest = await context.newPage();
  await guest.goto(activationPath((await waitForEmail(request, email)).HTML));
  await expect(guest.getByText('Paso 1 de 2')).toBeVisible();
  await guest.getByLabel('Nombre', { exact: true }).fill('Marta');
  await guest.getByLabel('Apellido').fill('Vélez');
  await fillAccount(guest, seedPassword());
  await guest.getByRole('button', { name: 'Continuar' }).click();
  await expect(guest).toHaveURL(/bienvenida\/avisos/);
  await expect(guest.getByText('Paso 2 de 2')).toBeVisible();
  await expect(guest.getByText('Stock bajo el mínimo')).toHaveCount(0);
  await noHorizontalScroll(guest);
  await guest.goto('/bienvenida/empresa');
  await expect(guest).not.toHaveURL(/bienvenida\/empresa/);

  // Su inicio trae una lista corta según su rol, distinta de la del propietario.
  await guest.goto('/app/inicio');
  await expect(guest.getByRole('heading', { name: 'Primeros pasos' })).toBeVisible();
  await expect(guest.getByText('Atiende tu primera orden')).toBeVisible();
  await expect(guest.getByText('WhatsApp conectado')).toHaveCount(0);
  await shoot(guest, '8-inicio-colaborador');
  await context.close();
});
