import { expect, test } from '@playwright/test';
import { login } from './support';

test.describe('Mi perfil', () => {
  test('edita sus datos y valida la contraseña actual', async ({ page }) => {
    const city = 'Samborondón';
    await login(page, 'gsuarez@tecnosur.ec');
    await page.goto('/app/perfil');
    await expect(page.getByRole('heading', { name: 'Gabriela Suárez' })).toBeVisible();
    await expect(page.getByLabel('Correo de acceso')).toHaveValue('gsuarez@tecnosur.ec');
    await expect(page.getByLabel('Cédula')).toHaveAttribute('readonly', '');
    await expect(page.getByLabel('Cargo')).toHaveAttribute('readonly', '');
    const cityField = page.getByLabel('Ciudad');
    if (await cityField.locator('option:checked').textContent() === city) await cityField.selectOption({ label: 'Daule' });
    else await cityField.selectOption({ label: city });
    await page.getByRole('button', { name: 'Guardar cambios' }).click();
    await expect(page.getByText('Cambios guardados')).toBeVisible();
    await expect(cityField.locator('option:checked')).not.toHaveText('Seleccionar');

    await page.getByRole('tab', { name: 'Seguridad' }).click();
    await expect(page.getByText('Esta sesión')).toBeVisible();
    await page.locator('#pw1').fill('ClaveIncorrecta1');
    await page.locator('#pw2').fill('NuevaClave2026x!');
    await page.locator('#pw3').fill('NuevaClave2026x!');
    await page.getByRole('button', { name: 'Cambiar contraseña' }).click();
    await expect(page.getByText('La contraseña actual no es correcta.')).toBeVisible();

    await page.getByRole('tab', { name: 'Empresas y roles' }).click();
    await expect(page.getByRole('article', { name: /TecnoSur/ })).toContainText('Ventas');
  });

  test('el calendario trae los feriados nacionales', async ({ page }) => {
    await login(page, 'gsuarez@tecnosur.ec');
    await page.goto('/app/calendario');
    await page.getByRole('button', { name: 'Lista', exact: true }).click();
    await expect(page.getByRole('button', { name: /Navidad/ })).toBeVisible();
  });
});
