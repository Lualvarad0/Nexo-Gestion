import { Page, expect } from '@playwright/test';
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';

/** Contraseña de los usuarios de ejemplo: E2E_PASSWORD o SEED_PASSWORD del .env (nunca está en el repositorio). */
export function seedPassword(): string {
  if (process.env['E2E_PASSWORD']) return process.env['E2E_PASSWORD'];
  const envFile = resolve(__dirname, '..', '..', '.env');
  if (existsSync(envFile)) {
    const line = readFileSync(envFile, 'utf8').split(/\r?\n/).find((l) => l.startsWith('SEED_PASSWORD='));
    if (line) return line.slice('SEED_PASSWORD='.length);
  }
  throw new Error('Define E2E_PASSWORD o SEED_PASSWORD en .env para correr las pruebas e2e.');
}

export const users = {
  superadmin: 'andres@nexogestion.app',
  manager: 'carla.mendoza@tecnosur.ec',
  technician: 'mvelez@tecnosur.ec',
  owner: 'hmendoza@tecnosur.ec',
  inventory: 'ploor@tecnosur.ec',
};

export async function login(page: Page, email: string, address = '/ingresar'): Promise<void> {
  await page.goto(address);
  await page.getByLabel('Correo').fill(email);
  await page.getByLabel('Contraseña', { exact: true }).fill(seedPassword());
  await page.getByRole('button', { name: 'Ingresar' }).click();
  await expect(page).not.toHaveURL(/ingresar/);
}

/** Entra con un usuario de varias empresas y abre la empresa indicada. */
export async function openWorkspace(page: Page, name: string): Promise<void> {
  if (page.url().includes('/espacios')) {
    await page.getByRole('button', { name: new RegExp(name) }).click();
  } else {
    await page.getByRole('button', { name: 'Cambiar de empresa' }).click();
    await page.getByRole('menuitem', { name: new RegExp(name) }).click();
  }
  await expect(page.getByRole('button', { name: 'Cambiar de empresa' })).toContainText(name);
}

/** Bandeja de Mailpit del stack de Docker (correos de prueba). */
export const MAILPIT = process.env['E2E_MAILPIT_URL'] ?? 'http://localhost:8025';

export interface MailpitMessage {
  ID: string;
  Subject: string;
  HTML: string;
  Text: string;
}

/** Espera el último correo enviado a una dirección y lo devuelve completo. */
export async function waitForEmail(request: import('@playwright/test').APIRequestContext, to: string): Promise<MailpitMessage> {
  for (let attempt = 0; attempt < 20; attempt++) {
    const search = await request.get(`${MAILPIT}/api/v1/search`, { params: { query: `to:"${to}"` } });
    const { messages } = (await search.json()) as { messages: { ID: string }[] };
    if (messages.length) return (await (await request.get(`${MAILPIT}/api/v1/message/${messages[0].ID}`)).json()) as MailpitMessage;
    await new Promise((r) => setTimeout(r, 500));
  }
  throw new Error(`No llegó ningún correo a ${to}.`);
}

/**
 * Suma stock por la API antes de una prueba que vende o reserva: la base de Docker no se reinicia entre corridas y las
 * pruebas van gastando unidades. Entra como el inventarista con el encabezado de cliente móvil (token en la respuesta).
 */
export async function ensureStock(request: import('@playwright/test').APIRequestContext, codes: string[], locationName: string, units = 20): Promise<void> {
  const base = (process.env['E2E_BASE_URL'] ?? 'http://localhost:8080') + '/api/v1';
  const headers = { 'X-Client-Type': 'mobile' };
  const login = await request.post(`${base}/auth/login`, { headers, data: { email: users.owner, password: seedPassword() } });
  const token = ((await login.json()) as { accessToken: string }).accessToken;
  const auth = { ...headers, Authorization: `Bearer ${token}` };
  const options = (await (await request.get(`${base}/inventory/options`, { headers: auth })).json()) as {
    products: { id: string; code: string }[];
    locations: { id: string; name: string }[];
  };
  const location = options.locations.find((l) => l.name === locationName)!.id;
  const lines = options.products.filter((p) => codes.includes(p.code)).map((p) => ({ productId: p.id, quantity: units, unitCost: null, serials: [] }));
  const entry = await request.post(`${base}/inventory/entries`, {
    headers: auth,
    data: { locationId: location, origin: 'Ajuste positivo', document: 'Stock para pruebas E2E', lines },
  });
  if (!entry.ok()) throw new Error(`No se pudo sumar stock de prueba: ${entry.status()} ${await entry.text()}`);
}

/** Día de Ecuador dentro de `days` días, en aaaa-mm-dd: las fechas fijas dejan de valer cuando pasan. */
export function inDays(days: number): string {
  return new Date(Date.now() - 5 * 3_600_000 + days * 86_400_000).toISOString().slice(0, 10);
}

/** Primer día con horas libres para el técnico: salta feriados y días ocupados por los datos de ejemplo u otras pruebas. */
export async function freeVisitSlot(request: import('@playwright/test').APIRequestContext, headers: Record<string, string>, technician: string, minutes: number): Promise<{ day: string; hour: string }> {
  for (let days = 5; days < 90; days++) {
    const day = inDays(days);
    const free = await request.get(`/api/visitas/disponibilidad?tecnicoId=${technician}&fecha=${day}&duracionMin=${minutes}`, { headers });
    expect(free.ok(), await free.text()).toBe(true);
    const hour = ((await free.json()) as { horasLibres: string[] }).horasLibres[0];
    if (hour) return { day, hour };
  }
  throw new Error('El técnico no tiene horas libres en los próximos 90 días.');
}

export const asTyped = (iso: string): string => iso.split('-').reverse().join('/');

/** Paso «Verificaciones y fotos» al finalizar una visita: marca todo y anota la velocidad si el tipo la pide. */
export async function completeVisitChecks(report: import('@playwright/test').Locator): Promise<void> {
  const checks = report.getByRole('group', { name: 'Verificaciones' }).getByRole('checkbox');
  await expect(checks.first()).toBeVisible();
  for (const check of await checks.all()) await check.check();
  const speed = report.getByLabel('Velocidad medida (Mbps)');
  if (await speed.isVisible()) await speed.fill('95');
}
