import { expect, test } from '@playwright/test';
import { login, users } from './support';

test.use({ serviceWorkers: 'block' });
test('actualiza el avatar y guarda o borra la firma con la barra de cambios', async ({ page }) => {
  await login(page, users.technician);
  await page.goto('/app/perfil/datos');
  const canvas = page.locator('nx-profile-signature canvas');
  const surface = (await canvas.boundingBox())!;
  await page.mouse.move(surface.x + 25, surface.y + 70);
  await page.mouse.down();
  await page.mouse.move(surface.x + 90, surface.y + 30, { steps: 5 });
  await page.mouse.up();
  await expect(page.getByText('Tienes cambios sin guardar')).toBeVisible();
  await page.getByRole('button', { name: 'Guardar cambios' }).click();
  await expect(page.getByText('Cambios guardados')).toBeVisible();
  await page.reload();
  await expect.poll(() => canvas.evaluate((node: HTMLCanvasElement) =>
    node.getContext('2d')!.getImageData(0, 0, node.width, node.height).data.some((value, index) => index % 4 === 3 && value > 0)
  )).toBe(true);
  await page.getByRole('button', { name: 'Borrar', exact: true }).click();
  await page.getByRole('button', { name: 'Guardar cambios' }).click();
  await expect(page.getByText('Tienes cambios sin guardar')).toBeHidden();

  await expect(page.getByRole('button', { name: 'Cambiar foto' })).toBeEnabled();
  await page.locator('.profile-photo input[type=file]').setInputFiles({
    name: 'prueba.png', mimeType: 'image/png',
    buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==', 'base64'),
  });
  await expect(page.locator('.profile-heading img')).toBeVisible();
  await expect(page.locator('nx-company-sidebar .user-avatar img')).toBeVisible();
  await page.getByRole('button', { name: 'Quitar', exact: true }).click();
  await expect(page.locator('.profile-heading img')).toHaveCount(0);
  await expect(page.locator('nx-company-sidebar .user-avatar img')).toHaveCount(0);
});
