import { expect, test } from '@playwright/test';
import { login, seedPassword, users, waitForEmail } from './support';

test('el propietario recibe el correo de invitación con la plantilla y crea su acceso', async ({ page, request }) => {
  const suffix = Date.now().toString(36);
  const ownerEmail = `propietario-${suffix}@ejemplo.test`;

  await login(page, users.superadmin);
  await page.goto('/plataforma/crear');
  await page.getByLabel('Nombre comercial').fill(`Ferretería E2E ${suffix}`);
  await page.getByLabel('Actividad comercial').selectOption({ label: 'Otra actividad' });
  await page.getByLabel('Razón social').fill(`Ferretería E2E ${suffix} S.A.`);
  await page.getByLabel('Responsable').fill('Lucía Andrade');
  await page.getByLabel('Correo de contacto').fill(ownerEmail);
  await page.getByRole('button', { name: 'Continuar' }).click();
  await page.getByRole('button', { name: 'Continuar' }).click();
  await page.getByRole('button', { name: 'Crear espacio aislado' }).click();
  await page.getByRole('button', { name: 'Continuar' }).click();
  await page.getByLabel('Mensaje adicional (opcional)').fill('Cualquier duda, escríbenos.');
  await page.getByRole('button', { name: 'Enviar invitación' }).click();
  await expect(page.getByRole('heading', { name: /Espacio creado para/ })).toBeVisible();

  const email = await waitForEmail(request, ownerEmail);
  expect(email.Subject).toBe(`Te invitaron a Ferretería E2E ${suffix} en Nexo Gestión`);
  expect(email.HTML).toContain('Activar mi cuenta');
  expect(email.HTML).toContain('Cualquier duda, escríbenos.');
  expect(email.Text).toContain('cuenta de Propietario');
  const link = /href="(http[^"]+\/activar\/[^"]+)"/.exec(email.HTML)?.[1];
  expect(link).toBeTruthy();

  // El enlace del correo abre el primer paso con la empresa y el nombre que se escribió al invitar.
  await page.context().clearCookies();
  await page.goto(new URL(link!).pathname);
  await expect(page.getByRole('heading', { name: `Bienvenido a Ferretería E2E ${suffix}` })).toBeVisible();
  await expect(page.getByLabel('Nombre', { exact: true })).toHaveValue('Lucía');
  await expect(page.getByRole('button', { name: 'Continuar' })).toBeDisabled();
  await page.getByLabel('Celular').fill('0998123456');
  await page.getByLabel('Contraseña', { exact: true }).fill(seedPassword());
  await page.getByLabel('Repite la contraseña').fill(seedPassword());
  await page.getByRole('checkbox').check();
  await page.getByRole('button', { name: 'Continuar' }).click();
  await expect(page).toHaveURL(/bienvenida\/empresa/);
  await page.getByRole('button', { name: 'Completar después' }).click();
  await page.getByRole('button', { name: 'Entrar a Nexo' }).click();
  await expect(page).toHaveURL(/app\/inicio/);
  await expect(page.getByRole('button', { name: 'Cambiar de empresa' })).toContainText(`Ferretería E2E ${suffix}`);

  // El enlace es de un solo uso.
  await page.goto(new URL(link!).pathname);
  await expect(page.getByRole('heading', { name: 'Este enlace ya se usó' })).toBeVisible();
});
