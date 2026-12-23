import { expect, test } from '@playwright/test';
import { login, users } from './support';

for (const [width, height, deviceScaleFactor] of [[1920, 1080, 1], [1920, 1080, 1.25], [1366, 768, 1], [1536, 864, 1.25]]) {
  test.describe(`Shell de empresa ${width}×${height} a ${deviceScaleFactor}x`, () => {
    test.use({ viewport: { width, height }, deviceScaleFactor });

    test('la agenda llega al borde y la cuenta permanece visible al desplazarse', async ({ page }) => {
      await login(page, users.technician);
      await page.getByRole('navigation', { name: 'Navegación principal' }).getByText('Visitas en sitio').click();
      await expect(page.locator('.field-layout')).toBeVisible();
      await expect(page.locator('.field-days [role=tab]')).toHaveCount(7);
      await expect(page.locator('.field-layout [role=status]').filter({ hasText: 'Cargando visitas' })).toHaveCount(0);
      const main = page.locator('.company-app > .main');
      for (const end of [false, true]) {
        if (end) await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
        await expect(page.getByRole('button', { name: 'Menú de cuenta' })).toBeInViewport({ ratio: 1 });
        await expect(page.getByRole('button', { name: 'Ayuda y soporte' })).toBeInViewport({ ratio: 1 });
        const metrics = await main.evaluate(el => ({
          gap: Math.round(document.documentElement.clientWidth - el.getBoundingClientRect().right),
          overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
          scroll: getComputedStyle(el).overflowY,
        }));
        expect(metrics).toEqual({ gap: 0, overflow: 0, scroll: 'visible' });
      }
      for (const card of await page.locator('.field-finished:has(button)').all()) {
        const tops = await card.locator('button').evaluateAll(buttons => buttons.map(b => b.getBoundingClientRect().top));
        expect(tops[0]).toEqual(tops[1]);
      }
    });
  });
}
