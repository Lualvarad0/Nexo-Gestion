import { expect, test } from '@playwright/test';
import { login, MAILPIT, users } from './support';

test.describe('Calendario', () => {
  test('muestra eventos, visitas y festivos del mes', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/calendario');
    await page.getByRole('button', { name: 'Lista' }).click();
    await expect(page.getByRole('button', { name: /Navidad/ }).first()).toBeVisible();
    await expect(page.getByRole('button', { name: /Visita: / }).first()).toBeVisible();
  });

  test('avisa del choque de horario, sugiere otro y envía la invitación', async ({ page, request }) => {
    const title = `Revisión E2E ${Date.now().toString(36)}`;
    await login(page, users.owner);
    await page.goto('/app/calendario');
    await page.getByRole('button', { name: 'Nuevo evento' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel(/^Título/).fill(title);
    await dialog.getByLabel('Tipo').selectOption({ label: 'Reunión virtual' });
    await dialog.getByLabel('Fecha').fill('2026-12-01');
    await dialog.getByLabel('Inicio').fill('15:15');
    await dialog.getByLabel('Fin').fill('15:45');
    await dialog.getByRole('button', { name: 'Kevin Jaramillo' }).click();
    await dialog.getByLabel(/^Enlace de la reunión/).fill('https://meet.google.com/e2e-test-abc');
    await dialog.getByRole('button', { name: 'Agregar invitado' }).click();
    await dialog.getByLabel('Nombre del invitado').fill('Invitado E2E');
    await dialog.getByLabel('Correo del invitado').fill('invitado-e2e@ejemplo.test');
    await dialog.getByRole('button', { name: 'Guardar evento' }).click();

    await expect(dialog.getByText(/Kevin Jaramillo tiene «Comité semanal de ventas»/)).toBeVisible();
    await dialog.locator('.alert-warn .chip').first().click();
    await dialog.getByRole('button', { name: 'Guardar evento' }).click();
    await expect(page.getByText('Evento creado e invitaciones enviadas.')).toBeVisible();

    await expect
      .poll(async () => {
        const search = await request.get(`${MAILPIT}/api/v1/search`, { params: { query: `to:"invitado-e2e@ejemplo.test"` } });
        return ((await search.json()) as { messages: { Subject: string }[] }).messages.map((m) => m.Subject).join('|');
      })
      .toContain(`Invitación: ${title}`);
  });

  test('ventas no puede crear eventos fijos de empresa', async ({ page }) => {
    await login(page, 'kjaramillo@tecnosur.ec');
    await page.goto('/app/calendario');
    await page.getByRole('button', { name: 'Nuevo evento' }).click();
    const types = page.getByRole('dialog').getByLabel('Tipo').locator('option');
    await expect(types).toHaveText(['Reunión interna', 'Reunión presencial', 'Reunión virtual']);
  });
});
