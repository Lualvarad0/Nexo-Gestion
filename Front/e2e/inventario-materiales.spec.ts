import { expect, test, type APIRequestContext } from '@playwright/test';
import { login, seedPassword, users } from './support';

/** Materiales usados en órdenes y visitas, conectados con el stock (escenarios 1 a 3 del rediseño de Inventario). */

async function session(request: APIRequestContext, email: string) {
  const response = await request.post('/api/v1/auth/login', { headers: { 'X-Client-Type': 'mobile' }, data: { email, password: seedPassword() } });
  expect(response.ok()).toBe(true);
  const auth = (await response.json()) as { accessToken: string; session: { user: { id: string } } };
  return { headers: { Authorization: 'Bearer ' + auth.accessToken }, id: auth.session.user.id };
}

type Session = Awaited<ReturnType<typeof session>>;

async function newOrder(request: APIRequestContext, tech: Session, issue: string): Promise<{ id: string; codigo: string }> {
  const catalog = (await (await request.get('/api/servicio/tipos-equipo', tech)).json()) as { tipos: { id: string }[]; hoy: string };
  const customers = (await (await request.get('/api/servicio/recepcion/clientes', tech)).json()) as { id: string }[];
  const datos = {
    solicitudId: crypto.randomUUID(), clienteId: customers[0].id, tipoEquipoId: catalog.tipos[0].id, tecnicoId: tech.id, marca: 'Lenovo',
    modelo: 'IdeaPad 3', serie: 'E2E-' + Date.now().toString(36), enciendeAlRecibir: 'NoProbado', accesorios: [], danosVisibles: [],
    estadoFisico: null, fallaReportada: issue, prioridad: 'Normal', fechaEntregaEstimada: catalog.hoy, valorEstimado: 25, abono: 0,
    formaPago: null, cancelado: false, observaciones: null, campos: null, etiquetasFotos: [],
  };
  const created = await request.post('/api/servicio/ordenes/recepcion', { headers: tech.headers, multipart: { datos: JSON.stringify(datos) } });
  expect(created.ok(), await created.text()).toBe(true);
  return (await created.json()) as { id: string; codigo: string };
}

async function article(request: APIRequestContext, s: Session, code: string) {
  const page = (await (await request.get(`/api/inventario/articulos?tipo=todos&q=${code}`, s)).json()) as {
    items: { id: string; codigo: string; stock: number; reservado: number; disponible: number }[];
  };
  return page.items.find((i) => i.codigo === code)!;
}

test('(2) finalizar un mantenimiento carga la receta, se ajusta una cantidad, se confirma y el stock baja con su movimiento', async ({ page, request }) => {
  const tech = await session(request, users.technician);
  const owner = await session(request, users.owner);
  const order = await newOrder(request, tech, 'Mantenimiento preventivo E2E');
  const before = await article(request, owner, 'MX4');

  await login(page, users.technician);
  await page.goto(`/app/servicio/ordenes/${order.id}`);
  const materials = page.locator('nx-materiales-usados');
  await expect(materials.getByRole('heading', { name: 'Materiales usados' })).toBeVisible();
  await materials.getByLabel('Tipo de servicio').selectOption({ label: 'Mantenimiento preventivo de laptop' });
  await expect(materials.getByText(/Consumo sugerido de «Mantenimiento preventivo de laptop»/)).toBeVisible();
  await expect(materials.getByText('sugerido', { exact: true })).toHaveCount(3);
  await expect(materials.getByText('Margen estimado')).toHaveCount(0); // el técnico no ve costos

  // 0.25 → 0.30 jeringa de pasta térmica.
  await materials.getByLabel('Cantidad de Pasta térmica Arctic MX-4').fill('0.3');
  if (process.env['INV_SHOTS']) await materials.screenshot({ path: process.env['INV_SHOTS'] + '/materiales.png' });
  await materials.getByRole('button', { name: 'Confirmar materiales' }).click();
  await expect(page.getByText('Materiales confirmados: se descontaron del stock.')).toBeVisible();
  await expect(materials.getByText(/ya se descontaron del stock/)).toBeVisible();
  await expect(materials.getByRole('button', { name: 'Más' })).toHaveCount(0); // solo lectura

  const after = await article(request, owner, 'MX4');
  expect(after.stock).toBeCloseTo(before.stock - 0.3, 3);
  const moves = (await (await request.get(`/api/inventario/movimientos?ordenId=${order.id}`, owner)).json()) as { tipo: string }[];
  expect(moves.filter((m) => m.tipo === 'SupplyUse')).toHaveLength(3);
});

test('(1) aprobar un presupuesto con un SSD lo reserva y baja el disponible', async ({ page, request }) => {
  const tech = await session(request, users.technician);
  const owner = await session(request, users.owner);
  const order = await newOrder(request, tech, 'Cambio de disco por SSD E2E');
  const ssd = await article(request, owner, 'KNG-A400-480');
  const saved = await request.put(`/api/servicio/ordenes/${order.id}/materiales`, { headers: tech.headers,
    data: { tipoServicio: null, lineas: [{ articuloId: ssd.id, cantidad: 1, ubicacionId: null, sugerido: false }] } });
  expect(saved.ok(), await saved.text()).toBe(true);

  const list = (await (await request.get(`/api/servicio/ordenes?q=${encodeURIComponent('SSD E2E')}`, tech)).json()) as { items: { id: string; rowVersion: number }[] };
  let version = list.items.find((i) => i.id === order.id)!.rowVersion;
  const move = async (hacia: string, extra: object = {}) => {
    const r = await request.post(`/api/servicio/ordenes/${order.id}/estado`, { headers: tech.headers, data: { hacia, rowVersion: version, ...extra } });
    expect(r.ok(), await r.text()).toBe(true);
    version = ((await r.json()) as { orden: { rowVersion: number } }).orden.rowVersion;
  };
  await move('Diagnosing');
  await move('PendingApproval', { presupuesto: { monto: 64, detalle: 'SSD + mano de obra' } });
  const decided = await request.post(`/api/servicio/ordenes/${order.id}/presupuesto/respuesta`, { headers: tech.headers, data: { aprobado: true, rowVersion: version } });
  expect(decided.ok(), await decided.text()).toBe(true);

  const reserved = await article(request, owner, 'KNG-A400-480');
  expect(reserved.reservado).toBe(ssd.reservado + 1);
  expect(reserved.disponible).toBe(ssd.disponible - 1);

  await login(page, users.owner);
  await page.goto('/app/inventario/repuestos');
  await page.getByRole('button', { name: /Reservados para órdenes/ }).click();
  await expect(page.getByRole('cell', { name: /^SSD Kingston A400 480 GB/ })).toBeVisible();
});

test('(3) una visita en sitio descuenta del kit del técnico', async ({ request }) => {
  const tech = await session(request, users.technician);
  const owner = await session(request, users.owner);
  const customers = (await (await request.get('/api/servicio/recepcion/clientes', tech)).json()) as { id: string }[];
  const day = new Date(Date.now() + (80 + Math.floor(Math.random() * 200)) * 86400000).toISOString().slice(0, 10);
  const scheduled = await request.post('/api/visitas', { headers: owner.headers, data: {
    clienteId: customers[0].id, direccion: 'Av. Kit 123', tipo: 'Instalacion', fecha: day, hora: '09:10', duracionMinutos: 30,
    tecnicoId: tech.id, contacto: 'Prueba', telefono: '0990000000', descripcion: 'Instalación de punto de red E2E', saldo: 0,
  } });
  expect(scheduled.ok(), await scheduled.text()).toBe(true);
  const visit = (await scheduled.json()) as { id: string };

  const kitBefore = (await (await request.get('/api/inventario/kits/mio', tech)).json()) as { ubicacionId: string; lineas: { codigo: string; actual: number }[] };
  const rj45 = await article(request, owner, 'RJ45-C6');
  const draft = await request.put(`/api/visitas/${visit.id}/materiales`, { headers: tech.headers,
    data: { tipoServicio: null, lineas: [{ articuloId: rj45.id, cantidad: 2, ubicacionId: null, sugerido: false }] } });
  expect(draft.ok(), await draft.text()).toBe(true);
  const body = (await draft.json()) as { lineas: { ubicacionId: string }[] };
  expect(body.lineas[0].ubicacionId).toBe(kitBefore.ubicacionId); // por defecto, el kit del técnico
  const confirmed = await request.post(`/api/visitas/${visit.id}/materiales/confirmar`, tech);
  expect(confirmed.ok(), await confirmed.text()).toBe(true);

  const kitAfter = (await (await request.get('/api/inventario/kits/mio', tech)).json()) as { lineas: { codigo: string; actual: number }[] };
  const qty = (k: { lineas: { codigo: string; actual: number }[] }) => k.lineas.find((l) => l.codigo === 'RJ45-C6')?.actual ?? 0;
  expect(qty(kitAfter)).toBe(qty(kitBefore) - 2);
  const warehouse = await article(request, owner, 'RJ45-C6');
  expect(warehouse.stock).toBe(rj45.stock - 2);
});
