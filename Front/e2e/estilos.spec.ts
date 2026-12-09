import { expect, test } from '@playwright/test';

// Protege contra el error que dejó la versión publicada sin estilos (CSP bloqueaba la hoja de estilos).
test('la hoja de estilos se aplica en la versión publicada', async ({ page }) => {
  const errors: string[] = [];
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  await page.goto('/ingresar');
  const button = page.getByRole('button', { name: 'Ingresar' });
  await expect(button).toHaveCSS('background-color', 'rgb(37, 99, 235)');
  await expect(page.getByLabel('Correo')).toHaveCSS('border-top-style', 'solid');
  expect(errors.filter((e) => /Content Security Policy|Refused/.test(e))).toEqual([]);
});
