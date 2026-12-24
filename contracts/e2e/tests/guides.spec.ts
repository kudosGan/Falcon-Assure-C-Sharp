// Follows the steps of the guides in tutorial/ against the demo organization.
// Needs a freshly seeded demo (DEMO_MODE=true). Run: npx playwright test guides
import { createHmac } from 'node:crypto';
import { expect, test, type Page } from '@playwright/test';

const DEMO_PASSWORD = 'Demo-Falcon-2026!';
const run = Date.now().toString(36);

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const menu = (page: Page, name: string) => page.getByRole('navigation').getByRole('link', { name, exact: true });
const section = (page: Page, title: string) =>
  page.locator('section', { has: page.getByRole('heading', { name: title, exact: true }) }).last();

async function signIn(page: Page, who: string, password = DEMO_PASSWORD) {
  await page.context().clearCookies();
  await page.goto('/app');
  await page.getByLabel('Email').fill(who.includes('@') ? who : `${who}@northwind.example`);
  await page.getByLabel('Password').fill(password);
  await button(page, 'Sign in').click();
}

async function demo(page: Page, who: string) {
  await signIn(page, who);
  await expect(page.getByText('Demo data — fictional organization')).toBeVisible();
}

async function downloads(page: Page, link: string) {
  const wait = page.waitForEvent('download');
  await page.getByRole('link', { name: link, exact: true }).first().click();
  expect((await wait).suggestedFilename()).toBeTruthy();
}

async function api(page: Page, method: string, path: string, data?: object) {
  const me = await (await page.request.get('/api/me')).json();
  const reply = await page.request.fetch(path, { method, data, headers: { 'x-csrf-token': me.csrf_token } });
  expect(reply.ok(), `${method} ${path}: ${reply.status()} ${await reply.text()}`).toBeTruthy();
  return reply.status() === 204 ? null : reply.json();
}

function totp(secret: string) {
  const bits = [...secret.replace(/=+$/, '')].map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0')).join('');
  const key = Buffer.from(bits.match(/.{8}/g)!.map((b) => parseInt(b, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30_000)));
  const hash = createHmac('sha1', key).update(counter).digest();
  const offset = hash[hash.length - 1] & 15;
  return String((hash.readUInt32BE(offset) & 0x7fffffff) % 1_000_000).padStart(6, '0');
}

test('getting started: demo sign-in, menu, account security', async ({ page }) => {
  await page.goto('/product');
  await page.getByRole('link', { name: 'Try the demo' }).click();
  await button(page, 'Sign in').click();
  await expect(page.getByText('Demo data — fictional organization')).toBeVisible();
  for (const item of ['Dashboard', 'Systems', 'Frameworks', 'CPCSC readiness', 'Policies', 'Risk', 'Action plans', 'Assistant', 'Reports', 'Users', 'Settings'])
    await expect(menu(page, item)).toBeVisible();
  await downloads(page, 'Export PDF');
  await button(page, 'Sign out').click();

  // A throwaway organization, so the demo accounts keep their passwords and no MFA.
  const email = `guide-${run}@example.com`;
  await page.goto('/app');
  await button(page, 'Create an organization').click();
  await page.getByLabel('Organization name').fill(`Guide ${run}`);
  await page.getByLabel('Your name').fill('Guide Reader');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password (12 characters or more)').fill('First-Password-123!');
  await button(page, 'Create').click();
  await menu(page, 'Settings').click();
  await page.getByRole('tab', { name: 'My account' }).click();
  await page.getByLabel('Current password').fill('First-Password-123!');
  await page.getByLabel('New password (12 characters or more)').fill('Second-Password-123!');
  await button(page, 'Change password').click();
  await expect(page.getByLabel('Current password')).toHaveValue('');
  await button(page, 'Set up MFA').click();
  const secret = await page.locator('code').innerText();
  await page.getByLabel('6-digit code').fill(totp(secret));
  await button(page, 'Turn on').click();
  await expect(page.getByText('MFA is on for your account.')).toBeVisible();
  await button(page, 'Sign out').click();
  await signIn(page, email, 'Second-Password-123!');
  await page.getByLabel('6-digit code').fill(totp(secret));
  await button(page, 'Verify').click();
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
});

test('authorize a new system, from scope to signed-ready documents', async ({ page }) => {
  test.setTimeout(300_000);
  await demo(page, 'admin');
  await menu(page, 'Systems').click();
  await button(page, 'New system').click();
  const nist = page.locator('select').first().locator('option', { hasText: 'NIST SP 800-53' });
  await page.locator('select').first().selectOption({ label: (await nist.textContent())! });
  await page.getByLabel('Name *').fill(`Guide portal ${run}`);
  await page.getByLabel('Owner').selectOption({ label: 'Casey Owner (demo)' });
  await page.getByLabel('Baseline or profile').selectOption({ label: 'Low' });
  await page.getByLabel('Scope').fill('All components');
  await button(page, 'Create').click();
  await expect(page.getByRole('heading', { name: `Guide portal ${run}` })).toBeVisible();
  const systemUrl = page.url();
  const id = Number(systemUrl.split('/').pop());
  await button(page, 'Move to next stage').click();
  await expect(page.locator('[aria-current="step"]')).toHaveText('Assess');

  await page.getByRole('link', { name: 'AC-1', exact: true }).click();
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await page.getByLabel('Status').selectOption('compliant');
  await page.getByLabel('Assessed maturity (0 to 5)').fill('3');
  await page.getByLabel('Implementation statement').fill('Reviewed yearly.');
  await button(page, 'Save').click();
  await page.getByRole('tab', { name: /Evidence/ }).click();
  await page.getByLabel(/^File/).setInputFiles({ name: 'review.txt', mimeType: 'text/plain', buffer: Buffer.from('Signed review') });
  await button(page, 'Upload').click();
  await expect(page.getByRole('link', { name: 'review.txt' })).toBeVisible();
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await button(page, 'Submit for review').click();
  await expect(page.getByText('In review', { exact: true })).toBeVisible();
  const controlUrl = page.url();

  await demo(page, 'manager');
  await page.goto(controlUrl);
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await button(page, 'Approve').click();
  await expect(page.getByText('Approved', { exact: true }).first()).toBeVisible();

  // The remaining controls repeat the same steps; do them through the API.
  const records = await api(page, 'GET', `/api/systems/${id}/assessments`);
  for (const record of records.filter((r: any) => r.review_state !== 'approved')) {
    await api(page, 'PATCH', `/api/assessments/${record.id}`, { status: 'compliant', maturity: 3, statement: 'Done.' });
    await api(page, 'POST', `/api/assessments/${record.id}/submit`);
    await api(page, 'POST', `/api/assessments/${record.id}/approve`);
  }
  await page.goto(systemUrl);
  for (const stage of ['Review', 'Authorize', 'Authorized']) {
    await button(page, 'Move to next stage').click();
    await expect(page.locator('[aria-current="step"]')).toHaveText(stage);
  }
  for (const link of ['Assessment report', 'Security plan (SSP)', 'Plan of action (CSV)']) await downloads(page, link);
  await button(page, 'Reopen assessment').click();
  await expect(page.locator('[aria-current="step"]')).toHaveText('Assess');
});

test('supplier assessment: gaps, AI plan, tasks and exports', async ({ page }) => {
  await demo(page, 'admin');
  await menu(page, 'Systems').click();
  await page.getByRole('link', { name: 'Supplier Portal' }).click();
  await page.getByLabel('Status').selectOption('deficient');
  await button(page, 'AI gap analysis').click();
  await expect(page.getByText('AI draft — review before saving')).toBeVisible();
  await button(page, 'Accept and save').click();
  await expect(page.getByText('AI draft — review before saving')).toBeHidden();
  await menu(page, 'Action plans').click();
  await page.getByRole('link', { name: 'Remediation plan - Supplier Portal' }).first().click();
  await button(page, 'New task').click();
  await page.getByLabel('Title').fill('Collect screenshots');
  await page.getByLabel('Status').selectOption('doing');
  await page.getByLabel('Linked control').selectOption({ index: 1 });
  await page.getByRole('checkbox', { name: 'Milestone' }).check();
  await button(page, 'Save').click();
  await expect(button(page, 'Collect screenshots')).toBeVisible();
  await expect(page.getByRole('img', { name: /Timeline/ })).toBeVisible();
  await menu(page, 'Systems').click();
  await page.getByRole('link', { name: 'Supplier Portal' }).click();
  for (const link of ['Security plan (SSP)', 'Plan of action (CSV)']) await downloads(page, link);
});

test('manage risk: register, edit, treat, export and AI suggestions', async ({ page }) => {
  await demo(page, 'admin');
  await menu(page, 'Risk').click();
  await button(page, 'New risk').click();
  await page.getByLabel('Title').fill(`Lost backup ${run}`);
  for (const field of ['Inherent likelihood', 'Inherent impact', 'Residual likelihood', 'Residual impact'])
    await page.getByLabel(field).selectOption('5');
  await page.getByLabel('Status').selectOption('unaddressed');
  await page.getByLabel('Treatment').fill('Encrypt backups.');
  await button(page, 'Save').click();
  await button(page, `Lost backup ${run}`).click();
  await page.getByLabel('Status').selectOption('mitigated');
  await button(page, 'Save').click();
  for (const title of ['Heat map (residual)', 'Risks by level', 'Score, last 30 days', 'Count by level, last 30 days', 'Top 5 risks', 'Systems with deficient or unassessed controls'])
    await expect(page.getByRole('heading', { name: title })).toBeVisible();

  await menu(page, 'Action plans').click();
  await button(page, 'New plan').click();
  await page.getByLabel('Name').fill(`Backups ${run}`);
  await button(page, 'Create').click();
  await button(page, 'New task').click();
  await page.getByLabel('Title').fill('Encrypt backups');
  await page.getByLabel('Linked risk').selectOption({ label: `Lost backup ${run}` });
  await page.getByLabel('Status').selectOption('done');
  await button(page, 'Save').click();

  await menu(page, 'Reports').click();
  await expect(page.locator('li', { hasText: /^risks/ }).getByRole('link', { name: 'CSV' })).toBeVisible();

  await menu(page, 'Systems').click();
  await page.getByRole('link', { name: 'Supplier Portal' }).click();
  await button(page, 'AI risk suggestions').click();
  await button(page, 'Accept and save').click();
  await expect(page.getByText('AI draft — review before saving')).toBeHidden();
});

test('shared service inheritance and policies', async ({ page }) => {
  await demo(page, 'admin');
  await menu(page, 'Systems').click();
  await page.getByRole('link', { name: `Guide portal ${run}` }).click();
  await button(page, 'Corporate Identity Service').click();
  await expect(page.getByText(/\d+ controls inherited/)).toBeVisible();

  await menu(page, 'Policies').click();
  await button(page, 'New policy').click();
  await page.getByPlaceholder('Search controls, e.g. AC-2').fill('AC-7');
  await page.getByRole('button', { name: /^AC-7 / }).first().click();
  await button(page, 'AI draft from these controls').click();
  await button(page, 'Accept and save').click();
  await expect(page.getByText('AI draft — review before saving')).toBeHidden();

  await button(page, 'New policy').click();
  await page.getByPlaceholder('Search controls, e.g. AC-2').fill('AC-8');
  await page.getByRole('button', { name: /^AC-8 / }).first().click();
  await page.getByLabel('Name *').fill(`Banner ${run}`);
  await page.getByLabel('Next review date').fill('2020-01-01');
  await page.getByLabel('Policy text').fill('Show a sign-in banner.');
  await button(page, 'Save').click();
  const card = section(page, `Banner ${run}`);
  await expect(card.getByRole('button', { name: 'Apply to systems' })).toBeDisabled();
  await card.getByRole('button', { name: 'Edit' }).click();
  await page.getByLabel('Status').selectOption('published');
  await page.getByLabel('Assessment result').selectOption('compliant');
  await page.getByLabel('Maturity').fill('3');
  await button(page, 'Save').click();
  await card.getByRole('button', { name: 'Apply to systems' }).click();
  await expect(page.getByText(/Updated \d+ assessments across \d+ systems\./)).toBeVisible();
});

test('control owner: draft, evidence review, comment, submit and ask', async ({ page }) => {
  await demo(page, 'owner');
  await menu(page, 'Systems').click();
  await page.getByRole('link', { name: 'Supplier Portal' }).click();
  await expect(button(page, 'AI gap analysis')).toHaveCount(0);
  await expect(button(page, 'AI risk suggestions')).toHaveCount(0);
  await page.getByRole('link', { name: 'AC-20', exact: true }).click();
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await button(page, 'AI draft statement').click();
  await button(page, 'Accept and save').click();
  await expect(page.getByText('The statement started as an AI draft that a person accepted.')).toBeVisible();
  await page.getByLabel('Comment').fill('Ready for review.');
  await button(page, 'Add comment').click();
  await expect(page.getByText('Ready for review.')).toBeVisible();
  await page.getByRole('tab', { name: /Evidence/ }).click();
  await page.getByLabel(/^File/).setInputFiles({ name: 'terms.txt', mimeType: 'text/plain', buffer: Buffer.from('Terms of use for external systems') });
  await button(page, 'Upload').click();
  await button(page, 'AI review').first().click();
  await button(page, 'Mark as reviewed').click();
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await page.getByLabel('Status').selectOption('deficient');
  await button(page, 'Save').click();
  await button(page, 'Submit for review').click();
  await expect(page.getByText('In review', { exact: true })).toBeVisible();
  await expect(button(page, 'Approve')).toHaveCount(0);

  await menu(page, 'Assistant').click();
  await expect(page.getByText('Your data goes to')).toBeVisible();
  await page.getByLabel('Question').fill('What do we know about account management?');
  await button(page, 'Ask').click();
  await expect(page.getByText(/Sources:/)).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Draft history' })).toBeVisible();
});

test('compliance manager saves a report template', async ({ page }) => {
  await demo(page, 'manager');
  await menu(page, 'Reports').click();
  await page.getByLabel('Dataset').selectOption('risks');
  await page.getByLabel('Name *').fill(`Open risks ${run}`);
  await page.getByLabel('Filter field').selectOption('status');
  await page.getByLabel('Filter contains').fill('unaddressed');
  await button(page, 'Save template').click();
  await expect(page.getByText(`Open risks ${run}`)).toBeVisible();
  await menu(page, 'Settings').click();
  await page.getByRole('tab', { name: 'Organization' }).click();
  await expect(page.getByText('You can view these settings but not change them.')).toBeVisible();
});

test('auditor reads and downloads but cannot change', async ({ page }) => {
  await demo(page, 'auditor');
  await menu(page, 'Systems').click();
  await expect(button(page, 'New system')).toHaveCount(0);
  await page.getByRole('link', { name: 'Supplier Portal' }).click();
  for (const link of ['Assessment report', 'Security plan (SSP)', 'Plan of action (CSV)']) await downloads(page, link);
  await page.getByRole('link', { name: 'AC-1', exact: true }).click();
  await page.getByRole('tab', { name: 'Assessment' }).click();
  await expect(button(page, 'Save')).toHaveCount(0);
  await menu(page, 'Reports').click();
  for (const name of ['systems', 'assessments', 'risks', 'tasks'])
    await expect(page.locator('li', { hasText: new RegExp(`^${name}`) }).getByRole('link', { name: 'PDF' })).toBeVisible();
  await menu(page, 'Assistant').click();
  await expect(page.getByLabel('Question')).toHaveCount(0);
  await menu(page, 'Settings').click();
  await page.getByRole('tab', { name: 'Audit log' }).click();
  await expect(page.getByRole('heading', { name: 'Audit log (append-only)' })).toBeVisible();
});

test('org admin: users, roles, AI settings, billing and audit log', async ({ page }) => {
  await demo(page, 'admin');
  await menu(page, 'Users').click();
  await button(page, 'New user').click();
  await page.getByLabel('Name *').fill(`New Person ${run}`);
  await page.getByLabel('Email').fill(`person-${run}@northwind.example`);
  await page.getByLabel('Role').selectOption({ label: 'Auditor' });
  await page.getByLabel('Password (12 characters or more)').fill('Person-Password-123!');
  await button(page, 'Create').click();
  await page.getByRole('link', { name: `New Person ${run}` }).click();
  await button(page, 'Require password reset').click();
  await expect(page.getByText(/Must reset password/)).toBeVisible();
  await button(page, 'Disable').click();
  await expect(button(page, 'Enable')).toBeVisible();
  for (const tab of ['Task list', 'Recent activity', 'Access control']) await page.getByRole('tab', { name: tab }).click();
  await page.getByLabel('Attributes (comma separated)').fill('finance');
  await button(page, 'Save').click();

  await menu(page, 'Settings').click();
  await page.getByRole('tab', { name: 'Organization' }).click();
  await expect(page.getByText('Billing is not configured in this installation.')).toBeVisible();
  await page.getByLabel('AI features enabled').uncheck();
  await button(page, 'Save').click();
  await menu(page, 'Assistant').click();
  await expect(page.getByText('AI is turned off')).toBeVisible();
  await menu(page, 'Settings').click();
  await page.getByRole('tab', { name: 'Organization' }).click();
  await page.getByLabel('AI features enabled').check();
  await button(page, 'Save').click();
  await page.getByRole('tab', { name: 'Audit log' }).click();
  await page.getByText('View', { exact: true }).first().click();
});

test('CPCSC Level 1 checklist and a framework written by hand', async ({ page }) => {
  await demo(page, 'admin');
  await menu(page, 'CPCSC readiness').click();
  await button(page, 'Start a Level 1 checklist').click();
  await page.getByLabel('Name *').fill(`Defence bid ${run}`);
  await page.getByLabel('Owner').selectOption({ label: 'Casey Owner (demo)' });
  await page.getByLabel('Scope').fill('Bid workstations');
  await button(page, 'Create').click();
  await expect(page.getByRole('link', { name: '03.01.01', exact: true })).toBeVisible();
  await menu(page, 'CPCSC readiness').click();
  const card = section(page, `Defence bid ${run}`);
  await expect(card.getByText('0 of 13 controls met')).toBeVisible();
  await expect(card.locator('li[data-done="true"]')).toHaveCount(1);

  await menu(page, 'Frameworks').click();
  await button(page, 'New framework').click();
  await page.getByLabel('Name *').fill(`House rules ${run}`);
  await page.getByLabel('Short key').fill(`house-${run}`);
  await page.getByLabel('Version *').fill('1');
  await button(page, 'Create').click();
  await button(page, 'Add control').click();
  await page.getByLabel('Control ID').fill('H-1');
  await page.getByLabel('Title').fill('Lock the server room');
  await page.getByLabel('Control statement').fill('The room stays locked.');
  await page.locator('form').getByRole('button', { name: 'Add control' }).click();
  await expect(page.getByText('Lock the server room')).toBeVisible();
});
