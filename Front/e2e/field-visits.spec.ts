import { expect, test } from '@playwright/test';
import { completeVisitChecks, freeVisitSlot, login, seedPassword, users } from './support';

test('abre la agenda en tres tamaños y finaliza una visita con firma en móvil', async ({ page, request }, info) => {
  const api = '/api/visitas';
  async function session(email: string) {
    const response = await request.post('/api/v1/auth/login', { headers: { 'X-Client-Type': 'mobile' }, data: { email, password: seedPassword() } });
    expect(response.ok()).toBe(true);
    const auth = await response.json() as { accessToken: string; session: { user: { id: string } } };
    return { headers: { Authorization: 'Bearer ' + auth.accessToken }, id: auth.session.user.id };
  }
  const tech = await session(users.technician);
  const owner = await session(users.owner);
  const customers = await (await request.get('/api/servicio/recepcion/clientes', tech)).json() as { id: string }[];
  const { day: start, hour } = await freeVisitSlot(request, tech.headers, tech.id, 45);
  const schedule = await request.post(api, { headers: owner.headers, data: {
    clienteId: customers[0].id, direccion: 'Avenida de verificación 123', tipo: 'Instalacion', fecha: start, hora: hour,
    duracionMinutos: 45, tecnicoId: tech.id, contacto: 'Cliente de prueba', telefono: '0991234567',
    descripcion: 'Instalar punto de red en recepción', saldo: 20,
  } });
  expect(schedule.ok(), await schedule.text()).toBe(true);
  const visit = await schedule.json() as { id: string };
  await login(page, users.technician);
  for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
    await page.setViewportSize({ width, height });
    await page.goto('/app/visitas?fecha=' + start);
    await expect(page.getByRole('heading', { name: 'Visitas en sitio' })).toBeVisible();
    await expect(page.getByText('Instalar punto de red en recepción', { exact: true })).toBeVisible();
    await expect(page.getByRole('tablist')).toBeVisible();
    const layout = page.locator('.field-layout');
    const widthChange = await layout.evaluate(el => el.scrollWidth - el.clientWidth);
    expect(widthChange).toBeLessThanOrEqual(2);
    await info.attach(`visitas-${width}x${height}`, { body: await page.screenshot({ animations: 'disabled' }), contentType: 'image/png' });
  }
  const card = page.locator('#visit-' + visit.id);
  await card.getByRole('button', { name: 'Salir hacia el cliente' }).click();
  await expect(card.getByText('En camino', { exact: true })).toBeVisible();
  await card.getByRole('button', { name: 'Llegué' }).click();
  await card.getByRole('button', { name: 'Finalizar visita' }).click();
  const report = page.getByRole('dialog', { name: /Finalizar visita/ });
  await report.getByLabel('Trabajo realizado').fill('Cable instalado y funcionamiento verificado.');
  const next = report.getByRole('button', { name: 'Siguiente' });
  await next.click();
  await next.click();
  await expect(report.getByRole('alert')).toContainText('Completa las verificaciones');
  await completeVisitChecks(report);
  await next.click();
  await expect(report.getByRole('heading', { name: 'Materiales usados' })).toBeVisible();
  await next.click();
  await report.getByLabel('Forma de pago').selectOption('Efectivo');
  await report.getByLabel('Nombre de quien firma').fill('Cliente de prueba');
  const canvas = report.getByLabel('Área de firma del cliente');
  await canvas.scrollIntoViewIfNeeded();
  const bounds = (await canvas.boundingBox())!;
  await page.mouse.move(bounds.x + 30, bounds.y + 25);
  await page.mouse.down();
  await page.mouse.move(bounds.x + 130, bounds.y + 55, { steps: 8 });
  await page.mouse.up();
  await report.getByRole('button', { name: 'Finalizar visita' }).click();
  await expect(card.getByRole('button', { name: 'Ver informe' })).toBeVisible();
  await expect(card.getByText(/Firmada/)).toBeVisible();
  const pdf = await request.get(api + '/' + visit.id + '/informe', tech);
  expect(pdf.ok()).toBe(true);
  expect(pdf.headers()['content-type']).toContain('application/pdf');
});

test('el técnico no puede pedir el calendario de otro usuario', async ({ request }) => {
  const response = await request.post('/api/v1/auth/login', { headers: { 'X-Client-Type': 'mobile' },
    data: { email: users.technician, password: seedPassword() } });
  const auth = await response.json() as { accessToken: string };
  const other = await request.get('/api/visitas?tecnicoId=01234567-89ab-4def-8123-456789abcdef',
    { headers: { Authorization: 'Bearer ' + auth.accessToken } });
  expect(other.status()).toBe(403);
});
