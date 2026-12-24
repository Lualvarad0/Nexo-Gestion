import { mkdirSync } from 'node:fs';
import { APIRequestContext, Page, expect, test } from '@playwright/test';
import { login, openWorkspace, seedPassword, users } from './support';

const API = (process.env['E2E_BASE_URL'] ?? 'http://localhost:8080') + '/api/v1';
const SHOTS = process.env['E2E_SHOTS'];
const SIZES = [{ name: '1440', width: 1440, height: 900 }, { name: '390', width: 390, height: 844 }] as const;
const day = (days: number) => new Date(Date.now() - 5 * 3_600_000 + days * 86_400_000).toISOString().slice(0, 10);

test.use({ serviceWorkers: 'block', deviceScaleFactor: SHOTS ? 2 : 1 });

/** Las empresas de la maqueta: nombre, plan, usuarios y lo que las distingue. */
const EXAMPLES: [string, string | null, number, object?][] = [
  ['TecnoSur', 'Professional', 13, { limitState: 'Grace' }], ['Systecompu', 'Professional', 5, { pay: 'Courtesy', until: day(97) }], ['ImpreSur Lima', 'Professional', 7],
  ['CeluPro Manta', 'Professional', 9], ['Electro Daule', 'Professional', 3, { pay: 'Trial', until: day(6) }], ['Clima Total', 'Professional', 11], ['Frío Express', 'Professional', 6],
  ['TecnoCasa Machala', 'Professional', 4], ['Doctor PC', 'Professional', 8], ['Servitec Milagro', 'Professional', 2], ['MegaFix', 'Professional', 10],
  ['Refrigeración Polar', 'Basic', 4, { limitState: 'AtLimit' }], ['Climatec Andina', 'Basic', 2, { status: 'Suspended' }], ['Lavadoras Express', 'Basic', 3], ['Celulares Rey', 'Basic', 1],
  ['Taller Don Lucho', 'Basic', 2], ['PC Zone', 'Basic', 3], ['Fix Móvil', 'Basic', 1], ['Electrónica Sur', 'Basic', 2], ['Técnicos Unidos', 'Basic', 4, { limitState: 'AtLimit' }],
  ['Grupo Andes', 'Enterprise', 26], ['Comercial Costa', 'Enterprise', 18], ['ServiNorte', 'Enterprise', 31],
  ['AgroMarket Daule', null, 0, { invitation: 'Pending', invitationSentAt: new Date(Date.now() - 3.1 * 86_400_000).toISOString() }], ['Ferretería Nobol', null, 0, { invitation: 'Expired' }],
  ['Óptica Visión', null, 0, { invitation: 'Pending', invitationSentAt: new Date(Date.now() - 1.1 * 86_400_000).toISOString() }],
];
const COLORS = ['#147a63', '#0d9488', '#7c3aed', '#2563eb', '#e11d48', '#d97706', '#0891b2', '#4f46e5', '#be185d', '#059669', '#9333ea', '#ea580c'];
const NAMES: Record<string, string> = { Basic: 'Básico', Professional: 'Profesional', Enterprise: 'Empresarial' };
const LIMITS: Record<string, number | null> = { Basic: 4, Professional: 12, Enterprise: null };

const companies = EXAMPLES.map(([name, plan, people, more], i) => {
  const { pay = 'Paid', until = null, ...rest } = (more ?? {}) as { pay?: string; until?: string | null };
  return {
    id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`, name, legalName: `${name} S.A.`, slug: `ws-${i}`, country: 'Ecuador', plan, planName: plan && NAMES[plan],
    status: plan ? 'Active' : 'Pending', statusReason: null, ownerName: 'Ana Paz', ownerEmail: 'ana@ejemplo.test', createdAt: '2026-09-01T15:00:00Z', users: people, userLimit: plan ? LIMITS[plan] : null,
    ownUserLimit: null, pendingInvitations: 0, limitState: 'Ok', graceEndsAt: null, isTest: false, invitation: 'Accepted', invitationSentAt: null, invitationExpiresAt: null, inventoryMode: 'OwnLocations',
    logoBackground: COLORS[i % COLORS.length], logoInitials: null,
    subscription: plan && { payment: pay, since: day(-40), until, atEnd: until && 'NotifyMe', reason: 'Ejemplo', assignedAt: '2026-11-14T15:00:00Z' }, ...rest,
  };
});

async function examples(page: Page) {
  await page.route(/\/api\/v1\/platform\/companies(\?.*)?$/, (route) => route.request().method() === 'GET' ? route.fulfill({ json: companies }) : route.continue());
  await page.route('**/api/v1/platform/plans/billing', async (route) => {
    const response = await route.fetch();
    await route.fulfill({ json: { ...(await response.json()), expected: 770, payingCompanies: 20 } });
  });
}

async function shot(page: Page, name: string, fullPage = true) {
  if (!SHOTS) return;
  mkdirSync(SHOTS, { recursive: true });
  // Con la ventana tan alta como la página, el menú fijo queda en su sitio y no tapa la lista.
  const size = page.viewportSize()!;
  if (fullPage) await page.setViewportSize({ width: size.width, height: Math.max(size.height, await page.evaluate(() => document.documentElement.scrollHeight)) });
  await page.waitForTimeout(250);
  await page.screenshot({ path: `${SHOTS}/${name}.png`, fullPage });
  await page.setViewportSize(size);
}

const noOverflow = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);

async function api(request: APIRequestContext) {
  const headers = { 'X-Client-Type': 'mobile' };
  const response = await request.post(`${API}/auth/login`, { headers, data: { email: users.superadmin, password: seedPassword() } });
  expect(response.ok()).toBeTruthy();
  return { ...headers, Authorization: `Bearer ${((await response.json()) as { accessToken: string }).accessToken}` };
}

for (const size of SIZES) {
  test(`la página por plan cuenta, filtra y busca · ${size.name}`, async ({ page }) => {
    await page.setViewportSize(size);
    await login(page, users.superadmin);
    await examples(page);
    await page.goto('/plataforma/planes');
    const tab = (name: string) => page.getByRole('tab', { name: new RegExp('^' + name) });
    const rows = page.locator('.rows li');

    await expect(tab('Todas')).toContainText('26');
    await expect(tab('Básico')).toContainText(/9\s*empresas · \$152\/mes/);
    await expect(tab('Profesional')).toContainText(/11\s*empresas · \$351\/mes/);
    await expect(tab('Profesional')).toContainText('1 al límite · 1 en cortesía');
    await expect(tab('Empresarial')).toContainText(/3\s*empresas · \$267\/mes/);
    await expect(tab('Sin plan')).toContainText('no pueden activarse');
    await expect(page.locator('nx-plan-strip')).toContainText('$0');
    await expect(page.locator('nx-plan-strip')).toContainText('$770 al activar cobros');
    await expect(page.locator('nx-plan-strip')).toContainText('Desactivados');
    await expect(page.getByRole('columnheader', { name: 'Empresarial' })).toBeVisible();
    await noOverflow(page);
    await shot(page, `todas-${size.name}`);

    await tab('Profesional').click();
    await expect(page).toHaveURL(/plan=Professional/);
    await expect(tab('Profesional')).toBeInViewport({ ratio: 0.99 });
    await expect(page.getByRole('heading', { name: 'Empresas en Profesional' })).toBeVisible();
    await expect(rows).toHaveCount(8);
    await expect(page.getByText('Mostrando 8 de 11')).toBeVisible();
    await expect(page.getByText('+2 usuarios por 15 días')).toBeVisible();
    await noOverflow(page);
    if (size.width < 800) {
      const list = (await page.locator('.lst').boundingBox())!, detail = (await page.locator('.pd').boundingBox())!;
      expect(list.y).toBeLessThan(detail.y);
    }
    await shot(page, `profesional-${size.name}`);

    await page.getByRole('button', { name: 'Ver todas' }).click();
    await expect(rows).toHaveCount(11);
    const filters = page.getByRole('group', { name: 'Filtros' });
    await expect(filters.getByRole('button')).toHaveText([/Todas\s*11/, /Al límite\s*1/, /Cortesía\s*1/, /En prueba\s*1/]);
    await filters.getByRole('button', { name: /Cortesía/ }).click();
    await expect(rows).toHaveCount(1);
    await expect(rows).toContainText('Sin costo hasta');
    await filters.getByRole('button', { name: /Al límite/ }).click();
    await expect(rows).toContainText('13/12');
    await expect(rows).toContainText('En gracia');
    await filters.getByRole('button', { name: /Todas/ }).click();
    await page.getByPlaceholder('Buscar empresa', { exact: true }).fill('frio');
    await expect(rows).toHaveCount(1);
    await expect(rows).toContainText('Frío Express');

    await page.getByRole('button', { name: 'Anual' }).click();
    await expect(tab('Profesional')).toContainText('$390 / año');
    await expect(page.locator('.pd')).toContainText('equivale a $32,50 al mes');

    await tab('Básico').click();
    await expect(filters.getByRole('button', { name: /Suspendidas/ })).toContainText('1');
    await expect(filters.getByRole('button', { name: /Cortesía/ })).toHaveCount(0);

    await tab('Sin plan').click();
    await expect(rows).toHaveCount(3);
    await expect(page.getByRole('heading', { name: 'Empresas por activar' })).toBeVisible();
    await expect(rows.filter({ hasText: 'Ferretería Nobol' })).toContainText('Invitación vencida');
    await noOverflow(page);
    await shot(page, `sin-plan-${size.name}`);

    await tab('Profesional').click();
    await page.getByPlaceholder('Buscar empresa', { exact: true }).fill('TecnoSur');
    await page.getByRole('button', { name: 'Opciones de TecnoSur' }).click();
    await expect(page.getByRole('menuitem')).toHaveText([/Cambiar plan/, /Dar cortesía/, /Abrir ficha de la empresa/, /Ver historial del plan/]);
    await page.getByRole('menuitem', { name: 'Dar cortesía' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toContainText('Ahora');
    await expect(dialog.getByRole('button', { name: /Cortesía/ })).toHaveAttribute('aria-pressed', 'true');
    await expect(dialog.getByRole('button', { name: /Pagado/ })).toBeDisabled();
    await dialog.getByLabel('Nuevo plan').selectOption({ label: 'Empresarial · $89' });
    await noOverflow(page);
    await shot(page, `asignar-cortesia-${size.name}`, false);
  });
}

test('asignar un plan exige el motivo y deja historial', async ({ page, request }) => {
  const headers = await api(request);
  const suffix = Date.now().toString(36);
  const name = `Sin Plan ${suffix}`;
  const created = await request.post(`${API}/platform/companies`, { headers, data: {
    name, legalName: `${name} S.A.`, contactName: 'Ana Paz', contactEmail: `ana-${suffix}@ejemplo.test`, country: 'Ecuador', inventoryMode: 'OwnLocations', slug: `ws-sp-${suffix}`,
  } });
  expect(created.ok(), await created.text()).toBeTruthy();
  const { id } = (await created.json()) as { id: string };
  await login(page, users.superadmin);
  await page.goto(`/plataforma/planes?empresa=${id}`);
  await expect(page.getByRole('tab', { name: /^Sin plan/ })).toHaveAttribute('aria-selected', 'true');
  await page.getByRole('button', { name: `Asignar plan a ${name}` }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toContainText('no puede activarse');
  await dialog.getByRole('button', { name: 'Asignar plan' }).click();
  await expect(dialog.getByRole('alert')).toContainText('Escribe el motivo');
  await dialog.getByLabel(/^Motivo/).fill('Empresa piloto');
  await dialog.getByRole('button', { name: 'Asignar plan' }).click();
  await expect(dialog).toHaveCount(0);
  await page.getByRole('tab', { name: /^Profesional/ }).click();
  await page.getByPlaceholder('Buscar empresa', { exact: true }).fill(name);
  await expect(page.locator('.rows li')).toContainText('Cortesía');
  await page.getByRole('button', { name: `Opciones de ${name}` }).click();
  await page.getByRole('menuitem', { name: 'Ver historial del plan' }).click();
  await expect(page.getByRole('dialog')).toContainText('Motivo: Empresa piloto');
});

test('editar el precio avisa a cuántas empresas afecta', async ({ page }) => {
  await login(page, users.superadmin);
  await examples(page);
  await page.goto('/plataforma/planes?plan=Professional');
  await page.getByRole('button', { name: 'Editar' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByLabel('Precio mensual (USD, sin IVA)')).toHaveValue('39');
  await expect(dialog.getByText(/afecta a las/)).toHaveCount(0);
  await dialog.getByLabel('Precio mensual (USD, sin IVA)').fill('45,50');
  await expect(dialog).toContainText('Cambiar el precio afecta a las 11 empresas de este plan');
  await expect(dialog).toContainText('30 días');
  await dialog.getByLabel('Exportación completa').check();
  await dialog.getByLabel('Inventario y bodegas').uncheck();
  await expect(dialog).toContainText('dejarán de ver: Inventario y bodegas');
  await shot(page, 'editar-plan-1440', false);
  await dialog.getByLabel('Precio anual').fill('barato');
  await dialog.getByRole('button', { name: 'Guardar' }).click();
  await expect(dialog.getByRole('alert')).toContainText('dos precios');
});

test('el propietario ve su plan sin datos de pago y no ve lo que no incluye', async ({ page, request }) => {
  const headers = await api(request);
  const list = (await (await request.get(`${API}/platform/companies`, { headers })).json()) as { id: string; slug: string }[];
  const { id } = list.find((c) => c.slug === 'ws-tecnosur')!;
  const assign = async (plan: string) => {
    const saved = await request.put(`${API}/platform/companies/${id}/subscription`, { headers, data: { plan, payment: 'Courtesy', until: day(97), atEnd: 'NotifyMe', reason: 'Empresa piloto' } });
    expect(saved.ok(), await saved.text()).toBeTruthy();
  };
  try {
    await assign('Professional');
    await login(page, users.owner);
    await openWorkspace(page, 'TecnoSur');
    for (const size of SIZES) {
      await page.setViewportSize(size);
      await page.goto('/app/configuracion/plan');
      await expect(page.getByRole('heading', { name: /^Plan Profesional · cortesía hasta el \d+ \w+/ })).toBeVisible();
      await expect(page.getByText(/^\d+ de 12$/)).toBeVisible();
      await expect(page.locator('nx-plan-settings')).not.toContainText('$');
      await noOverflow(page);
      await shot(page, `propietario-${size.name}`);
    }
    await page.setViewportSize(SIZES[0]);
    await assign('Basic');
    await page.goto('/app/inicio');
    await page.reload();
    await expect(page.getByRole('link', { name: /^Visitas/ })).toHaveCount(0);
    await page.goto('/app/configuracion/plan');
    await expect(page.locator('nx-plan-settings li.n', { hasText: 'Visitas en sitio' })).toBeVisible();
    await page.getByRole('link', { name: 'Mejorar mi plan' }).click();
    await expect(page.getByLabel(/Asunto/)).toHaveValue('Mejorar mi plan Básico');
  } finally {
    await assign('Professional');
  }
});
