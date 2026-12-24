import { mkdirSync, copyFileSync } from 'node:fs';
import { expect, test } from '@playwright/test';

// Demo data only. Writes the product page images and the tutorial images.
const PRODUCT = '../../frontend/public/screenshots';
const TUTORIAL = '../../tutorial/public/screenshots';

test('capture screenshots from the demo organization', async ({ page }) => {
  mkdirSync(PRODUCT, { recursive: true });
  mkdirSync(TUTORIAL, { recursive: true });
  const shot = async (name: string, product?: string) => {
    await page.waitForLoadState('networkidle');
    await expect(page.getByText('Loading…')).toHaveCount(0);
    await page.mouse.move(2, 2); // no hover tooltips in the picture
    await page.waitForTimeout(900); // client-side navigation does not reset networkidle
    await page.screenshot({ path: `${TUTORIAL}/${name}.png` });
    if (product) copyFileSync(`${TUTORIAL}/${name}.png`, `${PRODUCT}/${product}.png`);
  };
  await page.goto('/app?demo=1');
  await shot('sign-in');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
  await shot('dashboard');
  await page.getByRole('link', { name: 'Supplier Portal' }).click();
  await expect(page.getByRole('link', { name: 'AC-1', exact: true })).toBeVisible();
  await expect(page.locator('[aria-current="step"]')).toHaveText('Assess');
  await shot('system', 'authorize');
  await page.getByRole('link', { name: 'AC-1', exact: true }).click();
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await shot('control');
  await page.getByRole('link', { name: 'Action plans' }).click();
  await page.getByRole('link', { name: 'Portal remediation (Demo)' }).click();
  await expect(page.getByRole('img', { name: /Timeline/ })).toBeVisible();
  await shot('plan', 'supplier');
  await page.getByRole('link', { name: 'Frameworks', exact: true }).click();
  await expect(page.getByText('AC-1', { exact: false }).first()).toBeVisible();
  await shot('frameworks', 'migrate');
  await page.getByRole('link', { name: 'CPCSC readiness' }).click();
  await expect(page.getByRole('heading', { name: 'Level 1' })).toBeVisible();
  await shot('readiness');
  await page.getByRole('link', { name: 'Risk', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Risk', exact: true })).toBeVisible();
  await shot('risk', 'risk');
  await page.getByRole('link', { name: 'Policies' }).click();
  await expect(page.getByRole('heading', { name: 'Access Control Policy (Demo)' })).toBeVisible();
  await shot('policies', 'shared');
  await page.getByRole('link', { name: 'Assistant' }).click();
  await shot('assistant');
  await page.getByRole('link', { name: 'Users' }).click();
  await shot('users');
});
