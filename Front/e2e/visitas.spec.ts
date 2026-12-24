import { Locator, expect, test } from '@playwright/test';
import { asTyped, completeVisitChecks, freeVisitSlot, inDays, login, seedPassword, users } from './support';

async function pick(select: Locator, text: string): Promise<void> {
  const label = (await select.locator('option', { hasText: text }).first().textContent())?.trim() ?? text;
  await select.selectOption({ label });
}

test.describe('Visitas', () => {
  test('la oficina asigna una visita y el técnico la cierra desde su celular', async ({ page, browser, request }) => {
    const auth = (await (await request.post('/api/v1/auth/login', { headers: { 'X-Client-Type': 'mobile' }, data: { email: users.technician, password: seedPassword() } })).json()) as { accessToken: string; session: { user: { id: string } } };
    const { day, hour } = await freeVisitSlot(request, { Authorization: 'Bearer ' + auth.accessToken }, auth.session.user.id, 60);
    const reason = `Revisión de red E2E ${Date.now().toString(36)}`;
    await login(page, users.owner);
    await page.goto('/app/visitas/agenda');
    await page.getByRole('button', { name: 'Asignar visita' }).first().click();
    const dialog = page.getByRole('dialog');
    await pick(dialog.getByRole('combobox', { name: /^Cliente/ }), 'Clínica Santa Lucía');
    await expect(dialog.getByLabel('Ciudad')).toHaveValue('Samborondón');
    await dialog.getByLabel(/^Motivo/).fill(reason);
    await dialog.getByLabel('Fecha').fill(asTyped(day));
    await dialog.getByLabel('Hora').fill(hour.slice(0, 5));
    await pick(dialog.getByRole('combobox', { name: /^Asignar a/ }), 'Marco Vélez');
    await dialog.getByRole('button', { name: 'Asignar visita' }).click();
    await expect(page.getByText('Visita asignada a Marco Vélez.')).toBeVisible();

    const phone = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
    const mobile = await phone.newPage();
    await login(mobile, users.technician);
    await mobile.goto('/app/visitas?fecha=' + day);
    await expect(mobile.getByText(reason)).toBeVisible();
    const visit = mobile.getByRole('article').filter({ hasText: reason });
    await visit.getByRole('button', { name: 'Salir hacia el cliente' }).click();
    await visit.getByRole('button', { name: 'Llegué' }).click();
    await visit.getByRole('button', { name: 'Finalizar visita' }).click();
    const report = mobile.getByRole('dialog', { name: /Finalizar visita/ });
    const next = report.getByRole('button', { name: 'Siguiente' });
    await next.click();
    await expect(report.getByRole('alert')).toContainText('Describe el trabajo realizado.');
    await report.getByLabel('Trabajo realizado').fill('Se reemplazó el switch del área de laboratorio.');
    await next.click();
    await completeVisitChecks(report);
    await next.click();
    await next.click();
    await report.getByLabel('Nombre de quien firma').fill('Recepción');
    await report.getByRole('button', { name: 'Firmar con mi nombre escrito' }).click();
    await report.getByRole('button', { name: 'Finalizar visita' }).click();
    await expect(mobile.getByRole('article').filter({ hasText: 'Finalizada' }).filter({ hasText: 'Clínica Santa Lucía' }).first()).toBeVisible();
    await phone.close();

    await page.goto('/app/visitas/realizadas');
    const row = page.getByRole('row', { name: new RegExp(reason) });
    await expect(row.getByText('Realizada')).toBeVisible();
    // La oficina ve el resultado que escribió el técnico y anota la próxima acción.
    await row.click();
    const detail = page.getByRole('dialog');
    await expect(detail.getByLabel('Resultado')).toHaveValue('Se reemplazó el switch del área de laboratorio.');
    await detail.getByLabel('Próxima acción').fill('Cotizar cableado nuevo');
    await detail.getByRole('button', { name: 'Guardar' }).click();
    await expect(row).toContainText('Cotizar cableado nuevo');
    await page.goto('/app/visitas/seguimientos');
    await expect(row).toContainText('Cotizar cableado nuevo');
  });

  test('la oficina reprograma una visita pendiente desde su detalle', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/visitas/pendientes');
    await page.getByRole('row', { name: /V-315/ }).click();
    await page.getByRole('button', { name: 'Reprogramar' }).click();
    await page.getByLabel('Nueva fecha').fill(inDays(12));
    await page.getByLabel('Nueva hora').fill('11:00');
    await page.getByLabel('Motivo').fill('Cliente de viaje');
    await page.getByRole('dialog').getByRole('button', { name: 'Reprogramar' }).click();
    await expect(page.getByText('Visita V-315 reprogramada.')).toBeVisible();
    await expect(page.getByRole('row', { name: /V-315/ })).toContainText(`${asTyped(inDays(12))} 11:00`);
    await expect(page.getByRole('row', { name: /V-315/ }).getByText('Reprogramada')).toBeVisible();
  });

  test('el técnico no ve la agenda de la oficina', async ({ page }) => {
    await login(page, users.technician);
    await expect(page.getByRole('navigation').getByRole('link', { name: 'Visitas en sitio' }).first()).toBeVisible();
    await page.goto('/app/visitas/agenda');
    await expect(page.getByText('No tienes acceso')).toBeVisible();
  });
});
