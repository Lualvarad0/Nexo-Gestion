import { expect, test, type Page } from '@playwright/test';
import { asTyped, inDays, login, users } from './support';

// Sin service worker, para que las peticiones pasen por la prueba y no lleguen a guardar nada.
test.use({ serviceWorkers: 'block' });

const LAYOUT = '**/api/perfil/tableros/plataforma';
const ORDER = ['kpi', 'att', 'sys', 'mrr', 'plan', 'act', 'heat', 'fun', 'sop', 'aud'];
const block = (page: Page, id: string) => page.locator(`#bloque-${id}`);
const order = (page: Page) => page.locator('nx-board article').evaluateAll((all) => all.map((a) => a.id.replace('bloque-', '')));

/** Guarda la disposición en memoria: la prueba no toca el diseño real de quien usa esta cuenta. */
async function open(page: Page, url = '/plataforma/panel') {
  const saved = { layout: { order: [], hidden: [], widths: {} } as { order: string[]; hidden: string[]; widths: Record<string, number> } };
  await page.route(LAYOUT, async (route) => {
    const method = route.request().method();
    if (method === 'GET') return route.fulfill({ json: saved.layout });
    saved.layout = method === 'PUT' ? route.request().postDataJSON() : { order: [], hidden: [], widths: {} };
    return route.fulfill({ status: 204 });
  });
  await login(page, users.superadmin);
  await page.goto(url);
  await expect(block(page, 'mrr').locator('svg').first()).toBeVisible();
  return saved;
}

test('muestra los bloques en la disposición por defecto', async ({ page }) => {
  await open(page);
  expect(await order(page)).toEqual(ORDER);
  await expect(block(page, 'kpi').getByText('Empresas activas')).toBeVisible();
  // Cada fila tiene la misma altura.
  for (const [a, b] of [['att', 'sys'], ['mrr', 'plan'], ['act', 'heat']]) {
    const [x, y] = [await block(page, a).boundingBox(), await block(page, b).boundingBox()];
    expect(Math.abs(x!.height - y!.height)).toBeLessThan(1.5);
    expect(Math.abs(x!.y - y!.y)).toBeLessThan(1.5);
  }
});

test('personalizar: ordenar, cambiar el ancho, ocultar, añadir, recargar y restaurar', async ({ page }) => {
  const saved = await open(page);
  await page.getByRole('button', { name: 'Personalizar panel' }).click();

  await block(page, 'sys').getByRole('button', { name: 'Mover antes' }).click();
  await block(page, 'plan').getByRole('button', { name: 'Ancho M' }).click();
  await block(page, 'sop').getByRole('button', { name: 'Ocultar Soporte' }).click();
  await expect(block(page, 'sop')).toHaveCount(0);
  const tray = page.getByRole('region', { name: 'Bloques ocultos' });
  await expect(tray.getByRole('button', { name: /Soporte/ })).toBeVisible();
  await page.getByRole('button', { name: 'Listo' }).click();
  await expect(page.getByRole('region', { name: 'Personalizar el tablero' })).toHaveCount(0);

  await page.reload();
  await expect(block(page, 'mrr').locator('svg').first()).toBeVisible();
  expect((await order(page)).slice(0, 3)).toEqual(['kpi', 'sys', 'att']);
  await expect(block(page, 'sop')).toHaveCount(0);
  expect(saved.layout.widths['plan']).toBe(6);

  await page.getByRole('button', { name: 'Personalizar panel' }).click();
  await page.getByRole('region', { name: 'Bloques ocultos' }).getByRole('button', { name: /Soporte/ }).click();
  await expect(block(page, 'sop')).toBeVisible();
  await page.getByRole('button', { name: 'Restaurar' }).click();
  await expect(page.getByText('Diseño original restaurado')).toBeVisible();
  expect(await order(page)).toEqual(ORDER);
});

test('arrastrar un bloque cambia el orden', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: 'Personalizar panel' }).click();
  // La barra de edición queda fija arriba: se deja el bloque a media pantalla para no tapar el punto de destino.
  await block(page, 'sys').evaluate((e) => e.scrollIntoView({ block: 'center' }));
  const grip = (await block(page, 'sys').locator('.grip').boundingBox())!;
  const target = (await block(page, 'att').boundingBox())!;
  await page.mouse.move(grip.x + 8, grip.y + 8);
  await page.mouse.down();
  await page.mouse.move(grip.x - 40, grip.y + 20, { steps: 5 });
  await page.mouse.move(target.x + 60, target.y + 60, { steps: 12 });
  await page.mouse.up();
  await expect.poll(async () => (await order(page)).slice(0, 3)).toEqual(['kpi', 'sys', 'att']);
});

test('el periodo cambia los datos y «Personalizado» pide las fechas elegidas', async ({ page }) => {
  await open(page);
  const month = page.waitForResponse((r) => r.url().includes('/api/plataforma/panel?rango=30d'));
  await page.getByRole('button', { name: '30 días' }).click();
  expect((await month).status()).toBe(200);

  await page.getByRole('button', { name: 'Personalizado' }).click();
  const dialog = page.getByRole('dialog', { name: 'Elegir un rango de fechas' });
  const custom = page.waitForResponse((r) => r.url().includes('rango=personalizado'));
  await dialog.getByRole('button', { name: 'Últimos 7 días' }).click();
  await dialog.getByRole('button', { name: 'Aplicar' }).click();
  const url = new URL((await custom).url());
  expect((await custom).status()).toBe(200);
  expect([url.searchParams.get('desde'), url.searchParams.get('hasta')]).toEqual([inDays(-6), inDays(0)]);
  await expect(page.getByRole('button', { name: `${asTyped(inDays(-6))} – ${asTyped(inDays(0))}` })).toHaveAttribute('aria-pressed', 'true');
  await page.reload();
  await expect(page.getByRole('button', { name: asTyped(inDays(0)) })).toHaveAttribute('aria-pressed', 'true');
});

test('de 1600 a 390 px nada se superpone ni se desborda, también al personalizar', async ({ page }) => {
  test.setTimeout(90_000);
  await page.setViewportSize({ width: 1600, height: 1000 });
  await open(page);
  const problems: string[] = [];
  for (const editing of [false, true]) {
    if (editing) { await page.setViewportSize({ width: 1600, height: 1000 }); await page.getByRole('button', { name: 'Personalizar panel' }).click(); }
    for (let width = 1600; width >= 390; width -= editing ? 110 : 55) {
      await page.setViewportSize({ width, height: 1000 });
      await page.waitForTimeout(120);
      problems.push(...await page.evaluate(([w, mode]) => {
        const found: string[] = [];
        const say = (text: string) => found.push(`${w}${mode ? ' personalizar' : ''}: ${text}`);
        const over = document.documentElement.scrollWidth - innerWidth;
        if (over > 0) say(`desplazamiento horizontal de ${over} px`);
        const side = document.querySelector('aside.side')?.getBoundingClientRect();
        if (side?.width) for (const e of document.querySelectorAll('aside.side *')) if (e.getBoundingClientRect().right > side.right + 1) { say(`el menú se sale: ${e.className}`); break; }
        for (const bar of document.querySelectorAll('.tbx')) {
          const [t, h] = [bar.getBoundingClientRect(), bar.parentElement!.querySelector('h2')?.getBoundingClientRect()];
          if (h && t.left < h.right && h.left < t.right && t.top < h.bottom && h.top < t.bottom) say(`los botones tapan el título de ${bar.parentElement!.id}`);
        }
        const blocks = [...document.querySelectorAll<HTMLElement>('nx-board article')];
        const boxes = blocks.map((b) => b.getBoundingClientRect());
        blocks.forEach((b, i) => {
          const r = boxes[i];
          boxes.forEach((o, j) => { if (j > i && r.left < o.right - 1 && o.left < r.right - 1 && r.top < o.bottom - 1 && o.top < r.bottom - 1) say(`${b.id} sobre ${blocks[j].id}`); });
          for (const e of b.querySelectorAll<HTMLElement>('*')) {
            const q = e.getBoundingClientRect();
            if (q.width && !e.closest('.sr, .tbx') && (q.right > r.right + 1 || q.left < r.left - 1 || q.bottom > r.bottom + 1)) { say(`${b.id} desborda ${e.tagName} ${e.className}`); break; }
          }
          for (const e of b.querySelectorAll<HTMLElement>('h2, .big, .k .h, .delta, .btn')) if (e.scrollWidth > e.clientWidth + 1 && getComputedStyle(e).display !== 'inline') say(`${b.id} corta «${e.textContent?.trim().slice(0, 30)}»`);
        });
        return found;
      }, [width, editing ? 1 : 0] as const));
    }
  }
  expect([...new Set(problems)]).toEqual([]);
});
