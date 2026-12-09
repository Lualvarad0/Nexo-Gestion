import { expect, test } from '@playwright/test';
import { login, seedPassword, users } from './support';

test.use({ serviceWorkers: 'block' });

test('el inicio de sesión atribuye el desarrollo a Cornstone Development', async ({ page }) => {
  await page.goto('/ingresar');
  const credit = page.getByRole('link', { name: 'Cornstone Development', exact: true });
  await expect(credit).toBeVisible();
  await expect(credit).toHaveAttribute('href', 'https://www.alvarado-dev.com/');
});

test('Seguridad permite localizar una cuenta y pide confirmar la nueva contraseña', async ({ page }) => {
  await login(page, users.superadmin);
  await page.goto('/plataforma/contrasenas');
  await page.getByRole('combobox', { name: 'Empresa', exact: true }).selectOption({ label: 'TecnoSur · ws-tecnosur' });
  await page.getByRole('searchbox', { name: 'Buscar persona' }).fill(users.technician);
  await page.getByRole('button', { name: /Restablecer contraseña de/ }).click();
  const dialog = page.getByRole('dialog', { name: 'Restablecer contraseña' });
  await expect(dialog.getByLabel('Repetir contraseña')).toBeVisible();
  await expect(dialog.getByRole('button', { name: 'Restablecer contraseña' })).toBeDisabled();
  await dialog.getByRole('button', { name: 'Cancelar' }).click();
  await expect(dialog).toHaveCount(0);
});

test('las invitaciones muestran remitentes por empresa y Planes lista las asignaciones', async ({ page }) => {
  await login(page, users.superadmin);
  await page.route(/\/api\/v1\/platform\/companies\/[^/]+\/team\/invitations$/, route => route.fulfill({ json: [{
    inviterId: 'remitente', inviterName: 'Remitente de prueba', peopleCount: 1,
    invitations: [
      { id: '1', fullName: 'Invitado de prueba', email: 'invita@ejemplo.test', kind: 'Member',
        role: 'Técnico', sentAt: '2026-12-01T15:00:00Z', acceptedAt: null, status: 'Pending' },
      { id: '2', fullName: 'Invitado de prueba', email: 'invita@ejemplo.test', kind: 'Member',
        role: 'Técnico', sentAt: '2026-11-30T15:00:00Z', acceptedAt: null, status: 'Revoked' },
    ],
  }] }));
  await page.goto('/plataforma/invitaciones');
  await page.getByRole('searchbox', { name: 'Buscar invitaciones' }).fill('TecnoSur');
  await page.getByRole('button', { name: /TecnoSur/ }).first().click();
  const history = page.getByRole('region', { name: 'Personas que invitaron' });
  await expect(history.getByText('1 persona invitada · 2 envíos')).toBeVisible();
  await history.getByText('Remitente de prueba').click();
  await expect(history.getByText('Invitado de prueba', { exact: true }).first()).toBeVisible();
  await page.goto('/plataforma/planes');
  await page.getByRole('button', { name: /Profesional/ }).click();
  await expect(page.getByRole('region', { name: 'Empresas con plan Profesional' })).toBeVisible();
  await expect(page.getByRole('region', { name: 'Empresas con plan Básico' })).toHaveCount(0);
});

test('el administrador encuentra la programación y las preferencias de empresa', async ({ page }) => {
  await login(page, users.owner);
  await page.goto('/app/perfil/preferencias');
  await expect(page.getByRole('link', { name: 'Datos y módulos de la empresa', exact: true })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Preferencias de servicio técnico' })).toBeVisible();
  await page.goto('/app/stock/toma');
  await page.getByRole('button', { name: /Nueva sesión|Crear sesión de conteo/ }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByLabel(/Fecha programada/)).toBeVisible();
  await expect(dialog.getByLabel('Responsable del conteo')).toBeVisible();
});

test('un contador asignado entra al conteo dedicado', async ({ page }) => {
  await page.route('**/api/v1/auth/login', async route => {
    const response = await route.fetch();
    const result = await response.json();
    await route.fulfill({ response, json: { ...result, session: { ...result.session, countOnly: true } } });
  });
  await page.route('**/api/v1/inventory/counts', route => route.fulfill({ json: [] }));
  await login(page, users.technician);
  await expect(page).toHaveURL(/\/conteo-asignado$/);
  await expect(page.getByText('Hoy tienes una toma de inventario asignada.')).toBeVisible();
  await expect(page.locator('nx-company-sidebar')).toHaveCount(0);
});

test('la consola mantiene los controles dentro de la misma empresa', async ({ page }) => {
  await login(page, users.superadmin);
  await page.goto('/plataforma/empresas');
  await expect(page.getByLabel('Actividad comercial')).toBeVisible();
  await page.getByRole('searchbox', { name: 'Buscar empresas' }).fill('TecnoSur');
  await page.getByRole('article').filter({ has: page.getByRole('heading', { name: /TecnoSur/i }) })
    .getByRole('link', { name: 'Administrar empresa' }).click();
  const nav = page.getByRole('navigation', { name: 'Administración de la empresa' });
  await expect(page.getByRole('button', { name: 'Archivar empresa' })).toBeVisible();
  await page.getByRole('button', { name: 'Editar', exact: true }).click();
  await expect(page.getByRole('dialog').getByLabel('Actividad comercial')).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: 'Cancelar' }).click();
  await nav.getByRole('link', { name: 'Invitaciones y cupos' }).click();
  await expect(page).toHaveURL(/\/plataforma\/empresas\/[^/]+\/invitaciones$/);
  await expect(page.getByRole('region', { name: 'Cupo de la empresa' })).toBeVisible();
  await nav.getByRole('link', { name: 'Historial de empresa' }).click();
  await expect(page).toHaveURL(/\/plataforma\/empresas\/[^/]+\/historial$/);
  await expect(page.getByRole('region', { name: 'Historial' })).toBeVisible();
  await page.goto('/plataforma/control');
  await expect(page.getByRole('heading', { name: 'Empresas por actividad' })).toBeVisible();
  await page.getByRole('article').filter({ hasText: 'Reparación de celulares' }).getByRole('link', { name: 'Abrir directorio' }).click();
  await expect(page.getByLabel('Actividad comercial')).toHaveValue('MobileRepair');
});

test('el panel permite buscar una empresa y abrir la configuración de módulos', async ({ page }) => {
  await login(page, users.superadmin);
  await page.goto('/plataforma/panel');
  await page.getByRole('searchbox', { name: 'Buscar empresa' }).fill('TecnoSur');
  await page.getByRole('link', { name: /Administrar TecnoSur/ }).click();
  await page.getByRole('button', { name: 'Configurar módulos' }).click();
  const dialog = page.getByRole('dialog', { name: 'Configurar módulos' });
  await expect(dialog.getByRole('checkbox', { name: /Inicio/ })).toBeDisabled();
  await expect(dialog.getByRole('checkbox', { name: /Servicio técnico/ })).toBeEnabled();
  await expect(dialog.getByRole('button', { name: 'Guardar módulos' })).toBeDisabled();
});

test('la ruta del día abre el mapa y conserva el orden de las paradas', async ({ page }) => {
  await login(page, users.owner);
  const stop = { cliente: 'Cliente de prueba', tipo: 'Instalacion', fecha: '2026-12-07', hora: '09:00', duracionMinutos: 30,
    saldo: 0, estado: 'Pending', latitud: null, longitud: null, descripcion: 'Visita de prueba' };
  await page.route(/\/api\/visitas\?/, route => route.fulfill({ json: [
    { ...stop, id: 'a', direccion: 'Malecón 2000, Guayaquil' },
    { ...stop, id: 'b', direccion: 'Parque Centenario, Guayaquil', hora: '10:00' },
    { ...stop, id: 'c', direccion: 'Terminal Terrestre, Guayaquil', hora: '11:00' },
  ] }));
  await page.route('https://www.openstreetmap.org/export/embed.html?**', route => route.fulfill({ body: 'Mapa', contentType: 'text/html' }));
  await page.goto('/app/visitas?fecha=2026-12-07');
  await page.getByRole('button', { name: 'Ver mapa de Guayaquil' }).click();
  await expect(page.getByTitle('Mapa de Guayaquil en OpenStreetMap')).toBeVisible();
  const link = new URL((await page.getByRole('link', { name: 'Abrir recorrido' }).getAttribute('href'))!);
  expect(link.searchParams.get('origin')).toContain('Malecón 2000');
  expect(link.searchParams.get('waypoints')).toContain('Parque Centenario');
  expect(link.searchParams.get('destination')).toContain('Terminal Terrestre');
});

test('el superadministrador puede gestionar al equipo y revisar permisos', async ({ page, request }) => {
  await login(page, users.superadmin);
  await page.goto('/plataforma/empresas');
  await page.getByRole('searchbox', { name: 'Buscar empresas' }).fill('TecnoSur');
  const company = page.getByRole('article').filter({ has: page.getByRole('heading', { name: /TecnoSur/i }) });
  await expect(company.getByRole('link', { name: 'Equipo y permisos' })).toBeVisible();
  await page.getByRole('button', { name: /Más acciones de TecnoSur/i }).click();
  await page.getByRole('menuitem', { name: 'Equipo y permisos' }).click();
  await expect(page.getByRole('heading', { name: 'Equipo y permisos' })).toBeVisible();
  const companyId = new URL(page.url()).pathname.split('/')[3];
  const signIn = await request.post('/api/v1/auth/login', {
    headers: { 'X-Client-Type': 'mobile' },
    data: { email: users.technician, password: seedPassword() },
  });
  expect(signIn.ok()).toBeTruthy();
  const { accessToken } = await signIn.json() as { accessToken: string };
  const restricted = await request.get(`/api/v1/platform/companies/${companyId}/team`, {
    headers: { Authorization: `Bearer ${accessToken}` },
  });
  expect(restricted.status()).toBe(403);
  await page.getByRole('button', { name: 'Invitar persona' }).click();
  await expect(page.getByRole('dialog').getByLabel('Rol inicial')).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: 'Cancelar' }).click();
  await page.getByRole('searchbox', { name: 'Buscar personas' }).fill(users.technician);
  await page.getByRole('button', { name: /Excepciones/ }).click();
  const exceptions = page.getByRole('dialog', { name: 'Excepciones de permisos' });
  await exceptions.getByLabel('Módulo').selectOption('Inventory');
  await expect(exceptions.getByRole('option', { name: 'Heredar rol' }).first()).toBeAttached();
  await exceptions.getByRole('button', { name: 'Cancelar' }).click();
  await expect(page.getByRole('link', { name: 'Restablecer contraseña', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Retirar acceso' })).toBeVisible();
  await page.getByRole('button', { name: 'Cargo y sucursales' }).click();
  await expect(page.getByRole('dialog').getByLabel('Cargo', { exact: true })).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: 'Cancelar' }).click();
  await page.locator('.access-member').filter({ hasText: users.technician })
    .getByRole('button', { name: 'Cambiar rol' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('radio', { name: 'Supervisor' }).check();
  await expect(dialog.getByLabel('Permisos del rol').getByText('Inventario', { exact: true })).toBeVisible();
});

test('el inicio de ventas muestra indicadores comerciales', async ({ page }) => {
  await login(page, 'kjaramillo@tecnosur.ec');
  await page.goto('/app/inicio');
  await expect(page.getByRole('region', { name: 'Panel comercial' })).toBeVisible();
  await expect(page.getByText('Mis ventas del mes')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Mis órdenes de trabajo' })).toHaveCount(0);
});

test('el inicio del técnico conserva sus órdenes de trabajo', async ({ page }) => {
  await login(page, users.technician);
  await page.goto('/app/inicio');
  await expect(page.getByRole('heading', { name: 'Mis órdenes de trabajo' })).toBeVisible();
  await expect(page.getByRole('region', { name: 'Panel comercial' })).toHaveCount(0);
});

test('el asistente muestra el paso actual en pantallas anchas y estrechas', async ({ page }) => {
  await login(page, users.superadmin);
  await page.goto('/plataforma/crear');
  for (const viewport of [{ width: 1920, height: 1000 }, { width: 1366, height: 768 }, { width: 390, height: 844 }]) {
    await page.setViewportSize(viewport);
    await expect(page.getByRole('heading', { name: 'Datos de la empresa' })).toBeVisible();
    await expect(page.getByLabel('Progreso de creación').locator('[aria-current="step"]')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Continuar' })).toBeVisible();
  }
});

test('invitaciones usa tarjetas e historial muestra una línea de tiempo', async ({ page }) => {
  await login(page, users.superadmin);
  await page.goto('/plataforma/invitaciones');
  const invitation = page.locator('.invitation-card').first();
  await expect(invitation).toBeVisible();
  await invitation.click();
  await expect(invitation).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('region', { name: 'Detalle de la invitación' })).toBeVisible();
  const quota = page.getByRole('region', { name: 'Cupo de la empresa' });
  await expect(quota.getByText('Personas activas', { exact: true })).toBeVisible();
  await expect(quota.getByLabel('Límite de personas')).toBeVisible();
  await page.goto('/plataforma/historial');
  await page.locator('.audit-company summary').first().click();
  await expect(page.locator('.audit-timeline time').first()).toBeVisible();
  await expect(page.getByRole('button', { name: 'Seguridad y roles' })).toBeVisible();
});

test('la empresa recibe un aviso cuando queda un cupo', async ({ page }) => {
  await login(page, users.owner);
  await page.route(/\/api\/v1\/team\/options(?:\?|$)/, async route => {
    const response = await route.fetch();
    const options = await response.json();
    await route.fulfill({ response, json: { ...options, quota: { activeUsers: 8, pendingInvitations: 1, limit: 10, remaining: 1 } } });
  });
  await page.goto('/app/equipo/invitaciones');
  await expect(page.getByText('Queda 1 cupo para invitar.', { exact: false })).toBeVisible();
  await page.getByRole('button', { name: 'Invitar colaboradores' }).click();
  await expect(page.getByRole('dialog').getByText('Contacta al administrador de Nexo Gestión', { exact: false })).toBeVisible();
});

test('la recepción de un celular muestra el ícono y los datos del equipo', async ({ page }) => {
  await login(page, users.technician);
  await page.goto('/app/servicio-tecnico/recepcion');
  await page.locator('.intake-type').filter({ hasText: 'Celular / tablet' }).click();
  await expect(page.getByRole('heading', { name: 'Celular / tablet', exact: true })).toBeVisible();
  await expect(page.getByLabel('IMEI', { exact: true })).toBeVisible();
  await expect(page.getByText('Pantalla rota', { exact: true }).first()).toBeVisible();
});

test('una empresa puede elegir el enfoque de celulares y tablets en Órdenes', async ({ page }) => {
  await login(page, users.owner);
  await page.goto('/app/configuracion/servicio-tecnico/ordenes');
  const focus = page.getByLabel('Equipos que atiende la empresa');
  await focus.selectOption('Mobile');
  await expect(focus).toHaveValue('Mobile');
  await expect(page.getByRole('button', { name: 'Guardar enfoque' })).toBeEnabled();
});
