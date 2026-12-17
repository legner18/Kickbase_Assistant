import { expect, test } from '@playwright/test';

test('ohne Serveradresse startet die App auf "Verbinden"', async ({ page }) => {
  await page.goto('/');
  await expect(page).toHaveURL(/\/verbinden$/);
  await expect(page.locator('ion-content')).toContainText('Serveradresse');
});
