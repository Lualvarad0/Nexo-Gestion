import { expect, test } from '@playwright/test';
import { login, users } from './support';

if (process.env['E2E_CHANNEL']) test.use({ channel: process.env['E2E_CHANNEL'] });

test('Soporte conserva el cambio de columna y separa la sesión de empresa', async ({ page, browser, baseURL }) => {
  test.setTimeout(150000);
  await login(page, users.superadmin);
  await page.goto('/admin/soporte');
  await expect(page.locator('.lanes')).toBeVisible();
  const technician = await browser.newPage({ baseURL });
  try {
    const session = technician.waitForRequest(r => r.url().includes('/api/') && !!r.headers()['authorization']);
    await login(technician, users.technician);
    const subject = 'Consulta de horario QA ' + Date.now();
    const response = await technician.request.post('/api/soporte/tickets', {
      headers: { authorization: (await session).headers()['authorization'] },
      multipart: { asunto: subject, tipo: 'Consulta', prioridad: 'Media', modulo: 'servicio',
        contenido: '¿Cómo cambio el horario de atención del taller?' },
    });
    expect(response.ok()).toBeTruthy();
    const { id } = await response.json();
    const card = page.locator('.tk').filter({ hasText: subject });
    await expect(card).toBeVisible({ timeout: 15000 });
    await page.getByRole('searchbox', { name: 'Buscar ticket o empresa' }).fill(subject);
    await expect(page.locator('.tk')).toHaveCount(1);
    const target = page.locator('.colm').nth(2);
    const patch = page.waitForResponse(r => r.url().endsWith('/tickets/' + id) && r.request().method() === 'PATCH');
    await card.scrollIntoViewIfNeeded();
    const box = (await card.boundingBox())!;
    const to = (await target.boundingBox())!;
    await page.mouse.move(box.x+35,box.y+35);
    await page.mouse.down();
    await page.mouse.move(box.x+52,box.y+35,{steps:8});
    await page.mouse.move(to.x+60,to.y+65,{steps:24});
    await page.mouse.up();
    expect((await patch).ok()).toBeTruthy();
    await expect(target).toContainText(subject);
    await card.click();
    const pane = page.locator('.ticket-chat');
    await pane.getByRole('button', { name: 'Entrar como soporte' }).click();
    const code = await page.locator('#support-ticket').inputValue();
    expect(code).toMatch(/^TK-/);
    await expect(page.locator('#support-reason')).toHaveValue(new RegExp(code));
    const popup = page.context().waitForEvent('page');
    await page.locator('nx-support-access .btn-primary').click();
    const company = await popup;
    await expect(company.getByRole('region', {name: 'Modo soporte'})).toContainText(code, {timeout: 30000});
    await page.bringToFront();
    await page.locator('.mobile-back').first().click();
    const strip = page.locator('nx-active-session .strip');
    await expect(strip).toContainText(code);
    for (const width of [1600,1280,390]) {
      await page.setViewportSize({width,height:844});
      await expect.poll(()=>page.evaluate(()=>document.documentElement.scrollWidth)).toBe(width);
    }
    await strip.getByText('Cerrar y volver a Plataforma').click();
    await expect(strip).toBeHidden();
    await expect(page.getByText(/Acceso cerrado ·/)).toBeVisible();
  } finally {
    await technician.close();
  }
});
