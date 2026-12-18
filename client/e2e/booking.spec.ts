import { randomUUID } from 'node:crypto';
import { checkAccessibility, checkReflow } from './helpers/accessibility.ts';
import { openPage, signIn } from './helpers/auth.ts';
import { expect, test } from './helpers/test.ts';

test('public About and local sign-in', async ({ page }) => {
  await openPage(page, '/about');
  await expect(
    page.getByRole('heading', { name: 'About Booking' })
  ).toBeVisible();
  await checkAccessibility(page, 'public-about');
  await openPage(page, '/login');
  await expect(
    page.getByRole('heading', { name: 'Choose a local user' })
  ).toBeVisible();
  await checkAccessibility(page, 'local-sign-in');
});

test('team administrator profile and narrow navigation', async ({ page }) => {
  await signIn(page, '/me');
  await expect(page.getByRole('heading', { name: 'My profile' })).toBeVisible();
  await expect(
    page.getByRole('list', { name: 'Team memberships' })
  ).toContainText('Demo Booking');
  await checkAccessibility(page, 'profile');
  await page.setViewportSize({ height: 800, width: 320 });
  await checkAccessibility(page, 'profile-320');
  await checkReflow(page);
  await openPage(page, '/teams/demo-booking');
  await expect(
    page.getByRole('heading', { exact: true, name: 'Demo Booking' })
  ).toBeVisible();
  await expect(
    page.getByRole('navigation', { name: 'Team administration' })
  ).toBeVisible();
  await checkAccessibility(page, 'team-navigation-320');
  await checkReflow(page);
});

test('team resources populated and empty search results', async ({ page }) => {
  await signIn(page, '/teams/demo-booking/resources');
  await expect(
    page.getByRole('link', { exact: true, name: 'Edit Room 1155' })
  ).toBeVisible();
  await checkAccessibility(page, 'resources-populated');
  const search = page.getByRole('searchbox', { name: 'Search resources' });
  await search.fill(randomUUID());
  await expect(
    page.getByText('No resources match these filters.')
  ).toBeVisible();
  await checkAccessibility(page, 'resources-empty-results');
  await search.fill('');
  await expect(
    page.getByRole('link', { exact: true, name: 'Edit Room 1155' })
  ).toBeVisible();
});

test('team member table and add dialog keyboard dismissal', async ({
  page,
}) => {
  await signIn(page, '/teams/demo-booking/members');
  await expect(page.getByRole('table')).toContainText('Basic User');
  await checkAccessibility(page, 'members-populated');
  const add = page.getByRole('button', { exact: true, name: 'Add member' });
  await add.focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Add a team member' });
  await expect(dialog).toBeVisible();
  await checkAccessibility(page, 'add-member-dialog');
  await page.keyboard.press('Escape');
  await expect(dialog).not.toBeVisible();
});

test('team template editor initial and invalid states', async ({ page }) => {
  await signIn(page, '/teams/demo-booking/resource-templates');
  await expect(
    page.getByRole('checkbox', { name: 'Include archived templates' })
  ).toBeVisible();
  await checkAccessibility(page, 'team-templates');
  await page
    .getByRole('link', { exact: true, name: 'Create template' })
    .click();
  await expect(
    page.getByRole('textbox', { name: 'Template name' })
  ).toBeVisible();
  await checkAccessibility(page, 'template-editor');
  await page
    .getByRole('button', { exact: true, name: 'Create template' })
    .click();
  await expect(page.locator('#template-name-error')).toBeVisible();
  await checkAccessibility(page, 'template-validation');
});

test('site administrator workspace and populated tables', async ({ page }) => {
  await signIn(page, '/admin', true);
  await expect(page.getByRole('link', { name: /Manage teams/ })).toBeVisible();
  await checkAccessibility(page, 'site-admin-home');
  for (const [path, content] of [
    ['/admin/teams', 'Demo Booking'],
    ['/admin/spaces', 'Hunt Hall'],
    ['/admin/users', 'Accessibility Admin'],
  ]) {
    await openPage(page, path);
    await expect(page.getByRole('table')).toContainText(content);
    await checkAccessibility(page, path.slice(1).replaceAll('/', '-'));
  }
});
