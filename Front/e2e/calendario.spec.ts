import { expect, test } from '@playwright/test';
import { inDays, login, MAILPIT, users } from './support';

test.describe('Calendario', () => {
  test('muestra eventos, visitas y festivos del mes', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/calendario');
    await page.getByRole('button', { name: 'Lista', exact: true }).click();
    await expect(page.getByRole('button', { name: /Navidad/ }).first()).toBeVisible();
    await expect(page.getByRole('button', { name: /Visita: / }).first()).toBeVisible();
  });

  test('avisa del choque de horario, sugiere otro y envía la invitación', async ({ page, request }) => {
    const title = `Revisión E2E ${Date.now().toString(36)}`;
    await login(page, users.owner);
    await page.goto('/app/calendario');
    // Un martes cualquiera de las próximas semanas, para no depender de las fechas de los datos de ejemplo.
    const day = [14, 15, 16, 17, 18, 19, 20].map(inDays).find((d) => new Date(d + 'T12:00:00Z').getUTCDay() === 2)!;
    const dialog = page.getByRole('dialog').filter({ hasText: 'Guardar evento' });
    const busy = dialog.getByText(/Kevin Jaramillo.* tienen? «/).first();
    const created = page.getByText('Evento creado e invitaciones enviadas.');
    const fill = async (name: string, start: string, end: string) => {
      await page.getByRole('button', { name: 'Nuevo evento', exact: true }).first().click();
      await dialog.getByLabel(/^Título/).fill(name);
      await dialog.getByLabel('Fecha').fill(day);
      await dialog.getByLabel('Inicio').fill(start);
      await dialog.getByLabel('Fin').fill(end);
      await dialog.getByRole('button', { name: 'Kevin Jaramillo' }).click();
    };
    // Primero ocupa la hora de Kevin; si otra corrida ya la ocupó, basta con ese choque.
    await fill(`Ocupado E2E ${title}`, '15:00', '16:00');
    await dialog.getByRole('button', { name: 'Guardar evento' }).click();
    await expect(busy.or(page.getByText(/^Evento creado/)).first()).toBeVisible();
    if (await dialog.isVisible()) await dialog.getByRole('button', { name: 'Cancelar' }).click();
    const leave = page.getByRole('button', { name: /Salir sin guardar|Descartar/ });
    if (await leave.isVisible()) await leave.click();
    await expect(dialog).toHaveCount(0);

    await fill(title, '15:15', '15:45');
    await dialog.getByLabel('Tipo').selectOption({ label: 'Reunión virtual' });
    await dialog.getByLabel(/^Enlace de la reunión/).fill('https://meet.google.com/e2e-test-abc');
    await dialog.getByRole('button', { name: 'Agregar invitado' }).click();
    await dialog.getByLabel('Nombre del invitado').fill('Invitado E2E');
    await dialog.getByLabel('Correo del invitado').fill('invitado-e2e@ejemplo.test');
    await dialog.getByRole('button', { name: 'Guardar evento' }).click();

    await expect(busy).toBeVisible();
    await dialog.locator('.alert-warn .chip').first().click();
    await dialog.getByRole('button', { name: 'Guardar evento' }).click();
    await expect(created).toBeVisible();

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
    await page.getByRole('button', { name: 'Nuevo evento', exact: true }).click();
    const types = page.getByRole('dialog').getByLabel('Tipo').locator('option');
    await expect(types).toHaveText(['Reunión interna', 'Reunión presencial', 'Reunión virtual']);
  });
});
