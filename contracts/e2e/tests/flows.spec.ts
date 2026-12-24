import { expect, test, type Page } from '@playwright/test';

const PASSWORD = 'E2E-Password-123!';

async function newOrganization(page: Page) {
  const id = Date.now().toString(36) + Math.floor(Math.random() * 1000);
  await page.goto('/app');
  await page.getByRole('button', { name: 'Create an organization' }).click();
  await page.getByLabel('Organization name').fill(`E2E ${id}`);
  await page.getByLabel('Your name').fill('E2E Admin');
  await page.getByLabel('Email').fill(`e2e-${id}@example.com`);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Create', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
}

async function newSystem(page: Page, name: string, shared = false) {
  await page.getByRole('link', { name: 'Systems', exact: true }).click();
  await page.getByRole('button', { name: 'New system' }).click();
  await page.locator('select').first().selectOption({ label: await nist(page) });
  await page.getByLabel('Name *').fill(name);
  await page.getByLabel('Owner').selectOption({ label: 'E2E Admin' });
  await page.getByLabel('Baseline or profile').selectOption({ label: 'Low' });
  await page.getByLabel('Scope').fill('All components');
  if (shared) await page.getByLabel('Shared service other systems can inherit from').check();
  await page.getByRole('button', { name: 'Create', exact: true }).click();
  await expect(page.getByRole('heading', { name })).toBeVisible();
}

const nist = async (page: Page) =>
  (await page.locator('select').first().locator('option', { hasText: 'NIST SP 800-53' }).textContent())!;

test('public pages lead to the application', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('link', { name: 'See the product' }).click();
  await expect(page.getByRole('heading', { name: 'A working record of your compliance' })).toBeVisible();
  await page.getByRole('link', { name: 'Sign in' }).click();
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
});

test('scope a system, assess a control with evidence, and get the report', async ({ page }) => {
  await newOrganization(page);
  await newSystem(page, 'New portal');
  await page.getByRole('button', { name: 'Move to next stage' }).click();
  await expect(page.locator('[aria-current="step"]')).toHaveText('Assess');
  await page.getByRole('link', { name: 'AC-1', exact: true }).click();
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await page.getByLabel('Status').selectOption('compliant');
  await page.getByLabel('Assessed maturity').fill('3');
  await page.getByLabel('Implementation statement').fill('Reviewed yearly by the security lead.');
  await page.getByRole('button', { name: 'Save' }).click();
  await page.getByRole('tab', { name: /Evidence/ }).click();
  await page.getByLabel(/^File/).setInputFiles({ name: 'review.txt', mimeType: 'text/plain', buffer: Buffer.from('Signed review') });
  await page.getByRole('button', { name: 'Upload' }).click();
  await expect(page.getByRole('link', { name: 'review.txt' })).toBeVisible();
  await page.getByRole('link', { name: /← New portal/ }).click();
  const download = page.waitForEvent('download');
  await page.getByRole('link', { name: 'Assessment report' }).click();
  expect((await download).suggestedFilename()).toContain('assessment-report');
});

test('register a risk, treat it with a plan and see it on the dashboard', async ({ page }) => {
  await newOrganization(page);
  await page.getByRole('link', { name: 'Risk', exact: true }).click();
  await page.getByRole('button', { name: 'New risk' }).click();
  await page.getByLabel('Title').fill('Stolen laptop');
  for (const field of ['Inherent likelihood', 'Inherent impact', 'Residual likelihood', 'Residual impact'])
    await page.getByLabel(field).selectOption('4');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('Stolen laptop — High (16)')).toBeVisible();
  await page.getByRole('link', { name: 'Action plans' }).click();
  await page.getByRole('button', { name: 'New plan' }).click();
  await page.getByLabel('Name').fill('Encrypt laptops');
  await page.getByRole('button', { name: 'Create', exact: true }).click();
  await page.getByRole('button', { name: 'New task' }).click();
  await page.getByLabel('Title').fill('Turn on disk encryption');
  await page.getByLabel('Linked risk').selectOption({ label: 'Stolen laptop' });
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('img', { name: /Timeline/ })).toBeVisible();
});

test('a shared service passes its assessment to another system', async ({ page }) => {
  await newOrganization(page);
  await newSystem(page, 'Identity service', true);
  await newSystem(page, 'Intranet');
  await page.getByRole('button', { name: 'Identity service' }).click();
  await expect(page.getByText(/controls inherited/)).toBeVisible();
});

test('import a framework and mappings, then move a system to it', async ({ page }) => {
  await newOrganization(page);
  await newSystem(page, 'Legacy app');
  await page.getByRole('link', { name: 'Frameworks', exact: true }).click();
  await page.getByRole('button', { name: 'Import framework' }).click();
  await page.getByLabel('Name *').fill('Target set');
  await page.getByLabel('Short key').fill('target');
  await page.getByLabel('Version *').fill('1');
  await page.getByLabel('Source publication').fill('Test file');
  await page.getByLabel(/^File/).setInputFiles({ name: 'f.csv', mimeType: 'text/csv', buffer: Buffer.from('control_id,title\nT-1,One\nT-2,Two\n') });
  await page.getByRole('button', { name: 'Import', exact: true }).click();
  await page.getByRole('button', { name: 'Mappings' }).click();
  const card = page.locator('section', { has: page.getByRole('heading', { name: 'Import mappings' }) });
  await card.getByLabel(/^From/).selectOption({ index: 1 });
  await card.getByLabel(/^To/).selectOption({ label: 'Target set 1' });
  await card.getByLabel(/^File/).setInputFiles({ name: 'm.csv', mimeType: 'text/csv', buffer: Buffer.from('source_id,target_id,relation\nAC-1,T-1,equivalent\n') });
  await card.getByRole('button', { name: 'Import', exact: true }).click();
  await expect(page.getByText('1 added, 0 unknown.')).toBeVisible();
  await page.getByRole('link', { name: 'Systems', exact: true }).click();
  await page.getByRole('link', { name: 'Legacy app' }).click();
  await page.getByRole('button', { name: 'Move to framework' }).click();
  await page.getByLabel('Target framework').selectOption({ label: 'Target set 1' });
  await page.getByRole('button', { name: 'Move', exact: true }).click();
  await expect(page.getByText('1 controls mapped, 0 evidence files carried over, 1 gaps.')).toBeVisible();
});

test('publish a policy and apply it, edit a custom role, and switch to French', async ({ page }) => {
  await newOrganization(page);
  await newSystem(page, 'Files');
  await page.getByRole('link', { name: 'Policies' }).click();
  await page.getByRole('button', { name: 'New policy' }).click();
  await page.getByPlaceholder('Search controls, e.g. AC-2').fill('AC-2');
  await page.getByRole('button', { name: 'AC-2 Account Management', exact: true }).click();
  await page.getByLabel('Name *').fill('Accounts');
  await page.getByRole('button', { name: 'Save' }).click();
  await page.getByRole('button', { name: 'Edit' }).click();
  await page.getByLabel('Status').selectOption('published');
  await page.getByLabel('Assessment result').selectOption('compliant');
  await page.getByRole('button', { name: 'Save' }).click();
  await page.getByRole('button', { name: 'Apply to systems' }).click();
  await expect(page.getByText('Updated 1 assessments across 1 systems.')).toBeVisible();

  await page.getByRole('link', { name: 'Settings' }).click();
  await page.getByRole('tab', { name: 'Roles' }).click();
  await page.getByPlaceholder('New custom role name').fill('Reader');
  await page.getByLabel('systems read').check();
  await page.getByRole('button', { name: 'Create role' }).click();
  await page.getByRole('button', { name: 'Edit' }).click();
  await page.getByLabel('risks read').check();
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByPlaceholder('New custom role name')).toHaveValue('');

  await page.getByRole('tab', { name: 'My account' }).click();
  await page.getByRole('combobox').selectOption('fr');
  await expect(page.getByRole('link', { name: 'Tableau de bord' })).toBeVisible();
});
