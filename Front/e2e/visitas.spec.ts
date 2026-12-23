import { Locator, expect, test } from '@playwright/test';
import { asTyped, inDays, login, users } from './support';

async function pick(select: Locator, text: string): Promise<void> {
  const label = (await select.locator('option', { hasText: text }).first().textContent())?.trim() ?? text;
  await select.selectOption({ label });
}

test.describe('Visitas', () => {
  test('la oficina asigna una visita y el técnico la cierra desde su celular', async ({ page, browser }) => {
    const reason = `Revisión de red E2E ${Date.now().toString(36)}`;
    await login(page, users.owner);
    await page.goto('/app/visitas/agenda');
    await page.getByRole('button', { name: 'Asignar visita' }).first().click();
    const dialog = page.getByRole('dialog');
    await pick(dialog.getByRole('combobox', { name: /^Cliente/ }), 'Clínica Santa Lucía');
    await expect(dialog.getByLabel('Ciudad')).toHaveValue('Samborondón');
    await dialog.getByLabel(/^Motivo/).fill(reason);
    await pick(dialog.getByRole('combobox', { name: /^Asignar a/ }), 'Marco Vélez');
    await dialog.getByRole('button', { name: 'Asignar visita' }).click();
    await expect(page.getByText('Visita asignada a Marco Vélez.')).toBeVisible();

    const phone = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
    const mobile = await phone.newPage();
    await login(mobile, users.technician);
    await mobile.goto('/app/mis-visitas');
    await expect(mobile.getByText(reason)).toBeVisible();
    await mobile.getByRole('button', { name: 'Iniciar visita' }).click();
    await expect(mobile.getByText('Visita iniciada.')).toBeVisible();
    await mobile.getByRole('button', { name: 'Marcar como realizada' }).click();
    await expect(mobile.getByText('Escribe el resultado antes de marcarla.')).toBeVisible();
    await mobile.getByLabel(/^Resultado/).fill('Se reemplazó el switch del área de laboratorio.');
    await mobile.getByLabel('Próxima acción').fill('Cotizar cableado nuevo');
    await mobile.getByRole('button', { name: 'Marcar como realizada' }).click();
    await expect(mobile.getByText('Visita realizada.', { exact: false })).toBeVisible();
    await mobile.getByRole('button', { name: 'Crear seguimiento' }).click();
    await mobile.getByRole('dialog').getByRole('button', { name: 'Crear seguimiento' }).click();
    await expect(mobile.getByText('Seguimiento creado.')).toBeVisible();
    await phone.close();

    await page.goto('/app/visitas/realizadas');
    const row = page.getByRole('row', { name: new RegExp(reason) });
    await expect(row.getByText('Realizada')).toBeVisible();
    await expect(row).toContainText('Cotizar cableado nuevo');
    await page.goto('/app/clientes/seguimientos');
    await expect(page.getByRole('row', { name: /Cotizar cableado nuevo/ }).first()).toContainText('Visita V-');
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
    await expect(page.getByRole('navigation').getByRole('link', { name: 'Mis visitas' }).first()).toBeVisible();
    await page.goto('/app/visitas/agenda');
    await expect(page.getByText('No tienes acceso')).toBeVisible();
  });
});
