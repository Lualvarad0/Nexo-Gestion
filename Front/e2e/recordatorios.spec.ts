import { expect, test } from '@playwright/test';
import { login, users } from './support';

for (const [email, team] of [[users.technician, false], [users.owner, true]] as const) {
  test('campana y navegación de ' + (team ? 'propietario' : 'técnico'), async ({ page }) => {
    await login(page, email);
    await page.goto('/app/visitas');
    const bell = page.getByRole('button', { name: 'Notificaciones', exact: true });
    await expect(bell).toBeVisible();
    const result = page.waitForResponse(r => r.url().endsWith('/profile/pendientes') && r.ok());
    await bell.click();
    const data = await (await result).json();
    expect(data.team).toBe(team);
    const panel = page.locator('.pending-panel');
    await expect(panel).toContainText(team ? 'Pendientes de la empresa' : 'Mis pendientes');
    await expect(panel.locator('.pending-row')).toHaveCount(data.total);
    await expect(panel.getByText('Posponer 1 h', { exact: true })).toHaveCount(data.total);
    await expect(panel.getByText('Ya lo vi', { exact: true })).toHaveCount(data.total);
    if (!team) await expect(panel.locator('.decision')).toHaveCount(0);
    for (const [path, kind] of [['servicio', 'order'], ['visitas', 'visit'], ['inventario', 'tool']]) {
      const count = data.items.filter((item: { kind: string }) => item.kind === kind).length;
      const badge = page.locator('a[href="/app/' + path + '"] .nav-count');
      if (count) await expect(badge.first()).toHaveText(String(count));
      else await expect(badge).toHaveCount(0);
    }
    await page.keyboard.press('Escape');
    await expect(panel).toBeHidden();
  });
}
