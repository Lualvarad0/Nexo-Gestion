import { expect, test } from '@playwright/test';
import { asTyped, inDays, login, users } from './support';

test.use({ serviceWorkers: 'block' });

test('mueve la cuenta al pie y conserva el permiso de configuración', async ({ page }) => {
  await login(page, users.technician);
  await expect(page.locator('nx-company-header').getByRole('button', { name: /usuario|cuenta/ })).toHaveCount(0);
  const account = page.getByRole('button', { name: 'Menú de cuenta' });
  await account.click();
  const menu = page.getByRole('menu', { name: 'Cuenta' });
  await expect(menu.getByRole('menuitem', { name: 'Mi perfil' })).toBeVisible();
  await expect(menu.getByRole('menuitem', { name: 'Configuración de la empresa' })).toHaveCount(0);
  let bounds = (await menu.boundingBox())!;
  let trigger = (await account.boundingBox())!;
  expect(bounds.y + bounds.height).toBeLessThanOrEqual(trigger.y);
  await page.keyboard.press('Escape');
  await expect(account).toBeFocused();
  await page.getByRole('button', { name: 'Contraer menú' }).click();
  await account.click();
  bounds = (await menu.boundingBox())!;
  trigger = (await account.boundingBox())!;
  expect(bounds.x).toBeGreaterThan(trigger.x + trigger.width - 1);
  await page.keyboard.press('Escape');
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Abrir menú' }).click();
  await account.click();
  bounds = (await menu.boundingBox())!;
  trigger = (await account.boundingBox())!;
  expect(bounds.y + bounds.height).toBeLessThanOrEqual(trigger.y);
});

test('muestra Configuración de la empresa al administrador', async ({ page }) => {
  await login(page, users.owner);
  if (page.url().includes('/espacios')) {
    await page.getByRole('button', { name: /TecnoSur/ }).click();
  }
  await page.getByRole('button', { name: 'Menú de cuenta' }).click();
  await expect(page.getByRole('menuitem', { name: 'Configuración de la empresa' })).toBeVisible();
});

for (const viewport of [{ width: 390, height: 844 }, { width: 1920, height: 1000 }]) {
test(`agenda el servicio y permite elegir otra hora a ${viewport.width}px`, async ({ page }, info) => {
  await login(page, users.technician);
  for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
    await page.setViewportSize({ width, height });
    await page.goto('/app/servicio-tecnico/en-sitio');
    await expect(page.getByRole('heading', { name: 'Nuevo servicio en sitio' })).toBeVisible();
    await expect(page.getByRole('list', { name: 'Pasos para agendar' }).getByRole('listitem')).toHaveCount(4);
    await expect(page.getByRole('combobox', { name: 'Cliente' })).toHaveCount(1);
    await info.attach(`asistente-${width}x${height}`, { body: await page.screenshot({ animations: 'disabled' }), contentType: 'image/png' });
  }
  await page.setViewportSize(viewport);
  await page.getByRole('combobox', { name: 'Cliente' }).fill('an');
  await page.getByRole('listbox', { name: 'Clientes encontrados' }).getByRole('button').first().click();
  await expect(page.locator('.site-client')).toBeVisible();
  const address = page.getByLabel('Dirección de la visita');
  if (await address.isVisible()) await address.fill('Avenida de prueba 123');
  await page.getByRole('button', { name: /Siguiente/ }).click();
  await page.getByRole('button', { name: /Instalación de red/ }).click();
  await page.getByLabel('Detalle del trabajo').fill('Instalar un punto de red y revisar el router.');
  await page.getByPlaceholder('Agregar router, conectores, cable…').fill('RJ45');
  await page.getByRole('button', { name: /Conector RJ45/ }).click();
  await page.getByRole('button', { name: /Siguiente/ }).click();
  // Un feriado o un día ocupado no tiene horas: se prueba con los días siguientes.
  const hours = page.getByRole('group', { name: 'Horas libres' });
  const full = page.getByText('No hay horas libres este día', { exact: false });
  for (let days = 1; days <= 20; days++) {
    const answer = page.waitForResponse((r) => r.url().includes('fecha=' + inDays(days)));
    await page.getByRole('textbox', { name: 'Otra fecha' }).fill(asTyped(inDays(days)));
    await page.getByRole('textbox', { name: 'Otra fecha' }).press('Tab');
    await answer;
    await expect(hours.or(full)).toBeVisible();
    if (await hours.isVisible() && await hours.getByRole('button').count() > 1) break;
  }
  await hours.getByRole('button').first().click();
  await page.getByRole('button', { name: /Siguiente/ }).click();
  await page.route('**/api/servicio/en-sitio', route => route.fulfill({
    status: 409, json: { code: 'visit.slot_taken', detail: 'Esa hora se ocupó mientras agendabas. Elige otra.' },
  }), { times: 1 });
  await page.getByRole('button', { name: 'Agendar servicio' }).click();
  await expect(page.getByRole('alert')).toContainText('Esa hora se ocupó');
  await hours.getByRole('button').last().click();
  await page.getByRole('button', { name: /Siguiente/ }).click();
  await page.getByRole('button', { name: 'Agendar servicio' }).click();
  await expect(page.getByRole('heading', { name: /Servicio agendado/ })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Ver en Visitas en sitio' })).toBeVisible();
  await expect(page.getByRole('list', { name: 'Materiales reservados' })).toContainText('Conector RJ45');
});
}
