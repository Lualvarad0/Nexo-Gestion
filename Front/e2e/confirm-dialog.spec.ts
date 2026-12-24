import { expect, test } from '@playwright/test';
import { login, users } from './support';

test('confirma la salida de recepción y mantiene el foco en la acción segura', async ({ page }, info) => {
  await login(page, users.technician);
  await page.goto('/app/servicio-tecnico/recepcion');
  const dialog = page.getByRole('alertdialog', { name: '¿Salir sin registrar el equipo?' });
  const issue = page.getByLabel('Problema reportado por el cliente');
  const cancel = page.locator('nx-reception-page').getByRole('button', { name: 'Cancelar', exact: true }).filter({ visible: true });
  await issue.fill('El equipo se reinicia al conectarlo.');

  for (const [width, height] of [[1920, 1000], [1366, 768], [390, 844]]) {
    await page.setViewportSize({ width, height });
    await cancel.click();
    const keepEditing = dialog.getByRole('button', { name: 'Seguir editando' });
    await expect(keepEditing).toBeFocused();
    const bounds = (await dialog.boundingBox())!;
    expect(bounds.width).toBeCloseTo(width < 768 ? width : 440, 0);
    if (width < 768) expect(bounds.y + bounds.height).toBeCloseTo(height, 0);
    await info.attach(`dialogo-${width}x${height}`, { body: await page.screenshot({ animations: 'disabled' }), contentType: 'image/png' });
    await page.keyboard.press('Shift+Tab');
    await expect(dialog.getByRole('button', { name: 'Salir sin guardar' })).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await expect(cancel).toBeFocused();
  }

  await cancel.click();
  await expect(dialog).toBeVisible();
  await page.mouse.click(5, 5);
  await expect(dialog).toHaveCount(0);
  await expect(issue).toHaveValue('El equipo se reinicia al conectarlo.');

  await page.getByLabel('Contraseña o PIN de inicio').fill('clave-que-no-se-guarda');
  await page.getByRole('link', { name: 'Servicio técnico', exact: true }).last().click();
  await dialog.getByRole('button', { name: 'Guardar borrador y salir' }).click();
  await expect(page).toHaveURL(/servicio-tecnico$/);
  await page.goto('/app/servicio-tecnico/recepcion');
  await page.getByRole('button', { name: 'Recuperar borrador' }).click();
  await expect(issue).toHaveValue('El equipo se reinicia al conectarlo.');
  await expect(page.getByLabel('Contraseña o PIN de inicio')).toHaveValue('');
  await issue.fill('Borrador que se debe descartar.');
  await cancel.click();
  await dialog.getByRole('button', { name: 'Salir sin guardar' }).click();
  await expect(page).toHaveURL(/servicio\/ordenes$/);
  await page.goto('/app/servicio-tecnico/recepcion');
  await expect(issue).toHaveValue('');
  await expect(page.getByRole('button', { name: 'Recuperar borrador' })).toHaveCount(0);
});

test('cambiar el tipo pide confirmación y conserva los datos al cancelar', async ({ page }) => {
  await login(page, users.technician);
  await page.goto('/app/servicio-tecnico/recepcion');
  const password = page.getByLabel('Contraseña o PIN de inicio');
  await password.fill('clave-de-prueba');
  const router = page.getByText('Router / red', { exact: true });
  await router.click();
  const dialog = page.getByRole('alertdialog', { name: '¿Cambiar el tipo de equipo?' });
  await expect(dialog.getByRole('button', { name: 'Conservar tipo actual' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(dialog).toHaveCount(0);
  await expect(password).toHaveValue('clave-de-prueba');
  await router.click();
  await dialog.getByRole('button', { name: 'Cambiar tipo de equipo' }).click();
  await expect(page.getByLabel('Dirección MAC')).toBeVisible();
  await page.getByText('Laptop', { exact: true }).click();
  await expect(password).toHaveValue('');
});
