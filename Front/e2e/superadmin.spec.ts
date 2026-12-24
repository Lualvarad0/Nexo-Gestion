import { expect, test } from '@playwright/test';
import { login, users } from './support';

test.describe('Superadministrador', () => {
  test.beforeEach(async ({ page }) => {
    await login(page, users.superadmin);
  });

  test('ve el panel de plataforma sin datos operativos', async ({ page }) => {
    await expect(page).toHaveURL(/plataforma\/panel/);
    await expect(page.getByRole('article', { name: 'Indicadores' })).toBeVisible();
    await expect(page.getByText('Empresas activas').first()).toBeVisible();
    await page.goto('/app/inventario/catalogo');
    await expect(page).toHaveURL(/plataforma/);
  });

  test('crea un espacio con el asistente y envía la invitación del propietario', async ({ page }) => {
    const suffix = Date.now().toString(36);
    await page.goto('/plataforma/crear');
    await page.getByLabel('Nombre comercial').fill(`Prueba E2E ${suffix}`);
    await page.getByLabel('Actividad comercial').selectOption({ label: 'Otra actividad' });
    await page.getByLabel('Razón social').fill(`Prueba E2E ${suffix} S.A.`);
    await page.getByLabel('Responsable').fill('Persona de Prueba');
    await page.getByLabel('Correo de contacto').fill(`e2e-${suffix}@ejemplo.test`);
    await page.getByRole('button', { name: 'Continuar' }).click();

    await page.getByText('La empresa utiliza una bodega operada por otra entidad').click();
    await page.getByRole('button', { name: 'Continuar' }).click();
    await expect(page.getByText('Registra la entidad que opera la bodega.')).toBeVisible();
    await page.getByLabel('Entidad que opera la bodega').fill('LogiPacífico S.A.');
    await page.getByRole('button', { name: 'Continuar' }).click();

    await expect(page.getByLabel('Identificador del espacio')).toHaveValue(`ws-prueba-e2e-${suffix}`);
    const createResponsePromise = page.waitForResponse(response =>
      response.request().method() === 'POST' && new URL(response.url()).pathname.endsWith('/api/v1/platform/companies'));
    await page.getByRole('button', { name: 'Crear espacio aislado' }).click();
    const createdCompany = await (await createResponsePromise).json() as { isTest?: boolean };
    expect(createdCompany.isTest).toBe(true);
    await expect(page.getByText(/creado\. Registra a quien lo administrará/)).toBeVisible();
    await page.getByRole('button', { name: 'Continuar' }).click();
    await page.getByRole('button', { name: 'Enviar invitación' }).click();

    await expect(page.getByRole('heading', { name: `Espacio creado para Prueba E2E ${suffix}` })).toBeVisible();
    await expect(page.getByText('Pendiente').first()).toBeVisible();
  });

  test('el acceso de soporte exige motivo, es de solo lectura y queda en el historial', async ({ page }) => {
    await page.goto('/plataforma/empresas');
    await page.getByRole('searchbox', { name: 'Buscar empresas' }).fill('climatec');
    await page.getByRole('button', { name: 'Más acciones de Climatec Andina' }).click();
    await page.getByRole('menuitem', { name: 'Solicitar acceso de soporte' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', { name: 'Entrar como soporte' }).click();
    await expect(dialog.getByText('El motivo es obligatorio para acceder.')).toBeVisible();
    await dialog.getByLabel('Motivo').fill('Prueba e2e de soporte');
    await dialog.getByRole('button', { name: 'Entrar como soporte' }).click();

    const strip = page.getByRole('region', { name: 'Modo soporte' });
    await expect(strip).toContainText('Modo soporte en Climatec Andina');
    await strip.getByRole('button', { name: '+15 min' }).click();
    await expect(page.getByText('Sesión ampliada 15 min · queda registrado')).toBeVisible();
    await page.goto('/app/inventario/catalogo');
    await expect(page.getByRole('button', { name: 'Nuevo producto' })).toHaveCount(0);

    await strip.getByRole('button', { name: 'Volver a Plataforma' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Volver a Plataforma' }).click();
    await expect(page).toHaveURL(/plataforma\/panel/);
    await page.goto('/plataforma/historial');
    await expect(page.getByRole('button', { name: /cerró el acceso de soporte a Climatec Andina/ }).first()).toBeVisible();
    await expect(page.getByRole('button', { name: /amplió el acceso de soporte a Climatec Andina/ }).first()).toBeVisible();
  });
});
