import { expect, test } from '@playwright/test';
import { login, users } from './support';

test('las tablas se convierten en tarjetas hasta 768 px y vuelven a escritorio', async ({ page }) => {
  test.setTimeout(90000);
  await login(page, users.owner);
  for (const route of ['clientes/directorio', 'inventario/catalogo', 'stock/existencias', 'stock/movimientos', 'ventas/facturas']) {
    await page.goto('/app/' + route);
    const table = page.locator('table[nxResponsiveTable]').first();
    await expect(table.locator('tbody tr').first()).toBeVisible();
    for (const [width, height] of [[390, 844], [768, 1024], [1366, 768]]) {
      await page.setViewportSize({ width, height });
      if (width > 768) {
        await expect(table).not.toHaveClass(/rt-cards/);
        await expect(table.locator('thead')).toBeVisible();
        await expect(table.locator('[data-rt-injected]')).toHaveCount(0);
        continue;
      }
      await expect(table).toHaveClass(/rt-cards/);
      await expect(table.locator('.rt-row').first()).toBeVisible();
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width);
      const wide = await page.locator('table:visible:not(.sr-only),.table-wrap:visible,.budget-scroll:visible').evaluateAll(
        nodes => nodes.filter(n => n.scrollWidth > innerWidth || n.scrollWidth > n.clientWidth + 1).map(n => n.className)
      );
      expect(wide, route).toEqual([]);
    }
  }
});

