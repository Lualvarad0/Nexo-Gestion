import { expect, test } from '@playwright/test';
import { login, seedPassword, users, waitForEmail } from './support';

test.describe('Equipo y permisos', () => {
  test('el propietario invita a un colaborador que entra con el rol asignado', async ({ page, browser, request }) => {
    const email = `campo-${Date.now().toString(36)}@ejemplo.test`;
    await login(page, users.owner);
    await page.goto('/app/equipo/invitaciones');
    await page.getByRole('button', { name: 'Invitar colaboradores' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel(/^Correos electrónicos/).fill(email);
    await dialog.getByLabel('Nombre (opcional)').fill('Rosa Campo');
    await dialog.getByRole('button', { name: 'Continuar' }).click();
    await dialog.getByRole('radio', { name: /Personal de campo/ }).check();
    await dialog.getByRole('button', { name: 'Sucursal Daule' }).click();
    await dialog.getByRole('button', { name: 'Continuar' }).click();
    await expect(dialog).toContainText('Personal de campo');
    await dialog.getByRole('button', { name: 'Enviar invitaciones' }).click();
    await expect(page.getByText('Invitación enviada a 1 persona(s).')).toBeVisible();
    await expect(page.getByRole('row', { name: new RegExp(email) }).getByText('Pendiente')).toBeVisible();

    const mail = await waitForEmail(request, email);
    expect(mail.Subject).toContain('te invitó a TecnoSur');
    const link = /href="(http[^"]+\/invitacion\/[^"]+)"/.exec(mail.HTML)?.[1];
    expect(link).toBeTruthy();

    const guest = await (await browser.newContext()).newPage();
    await guest.goto(new URL(link!).pathname);
    await expect(guest.getByText('Personal de campo').first()).toBeVisible();
    await guest.getByLabel('Crea tu contraseña').fill(seedPassword());
    await guest.getByRole('button', { name: 'Crear acceso y entrar' }).click();
    await expect(guest).toHaveURL(/app\/inicio/);
    await expect(guest.getByRole('navigation').getByRole('link', { name: 'Visitas' }).first()).toBeVisible();
    await expect(guest.getByRole('navigation').getByRole('link', { name: 'Ventas' })).toHaveCount(0);

    await page.reload();
    await expect(page.getByRole('row', { name: new RegExp(email) }).getByText('Aceptada')).toBeVisible();
  });

  test('cambia el responsable de un colaborador y muestra la matriz de permisos', async ({ page }) => {
    await login(page, users.owner);
    await page.goto('/app/equipo/usuarios');
    await page.getByRole('row', { name: /Byron Alvarado/ }).getByRole('button', { name: 'Editar' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Cargo').fill('Instalador de redes');
    await dialog.getByRole('button', { name: 'Guardar' }).click();
    await expect(page.getByText('Datos de Byron Alvarado actualizados.')).toBeVisible();
    await expect(page.getByRole('row', { name: /Byron Alvarado/ })).toContainText('Instalador de redes');

    await page.goto('/app/equipo/roles');
    await page.getByRole('button', { name: 'Técnico', exact: true }).click();
    await expect(page.getByRole('row', { name: /Servicio técnico/ }).getByLabel('Permitido')).toHaveCount(3);
    await expect(page.getByRole('row', { name: /^Ventas/ }).getByLabel('Permitido')).toHaveCount(0);

    await page.goto('/app/equipo/organigrama');
    await expect(page.getByText('Supervisor: Luis Chiriboga').first()).toBeVisible();
  });

  test('el técnico no ve Equipo y permisos', async ({ page }) => {
    await login(page, users.technician);
    await page.goto('/app/equipo/usuarios');
    await expect(page.getByText('No tienes acceso')).toBeVisible();
  });
});
