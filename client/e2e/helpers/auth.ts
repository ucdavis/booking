import type { Page } from '@playwright/test';
import { expect } from './test.ts';

export async function openPage(page: Page, path: string) {
  const response = await page.goto(path, { waitUntil: 'domcontentloaded' });
  expect(response?.ok(), `Open ${path}`).toBe(true);
}

export async function signIn(page: Page, path: string, siteAdmin = false) {
  await openPage(page, `/login?returnUrl=${encodeURIComponent(path)}`);
  await expect(
    page.getByRole('heading', { name: 'Choose a local user' })
  ).toBeVisible();
  if (siteAdmin) {
    await page
      .getByRole('textbox', { name: 'Email, IAM ID, or Kerberos ID' })
      .fill('a11y-admin');
    await page.getByRole('button', { name: 'Sign in as this person' }).click();
  } else {
    await page.getByRole('button', { name: 'Sign in as Basic User' }).click();
  }
  await expect(page).toHaveURL(path);
  const response = await page.request.get('/api/user/me');
  await expect(response).toBeOK();
  expect(await response.json()).toMatchObject({
    iamId: siteAdmin ? 'a11y-admin' : 'sandbox-10002',
    isSiteAdmin: siteAdmin,
    roles: ['User'],
  });
  if (!siteAdmin) {
    const access = await page.request.get('/api/teams/demo-booking');
    expect(access.ok()).toBe(true);
    expect(await access.json()).toMatchObject({
      isSiteAdmin: false,
      roles: ['admin'],
    });
  }
}
