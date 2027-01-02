import { Page } from '@playwright/test';

/** Like the styles of the app. */
export function isSmall(page: Page): boolean {
  return page.viewportSize()!.width <= 820;
}

/** On small screens the pages and the account are in the menu. */
async function choose(page: Page, role: 'link' | 'button', name: string): Promise<void> {
  if (isSmall(page)) {
    await page.getByRole('button', { name: 'Menu' }).click();
    await page.getByRole('menuitem', { name }).click();
  } else {
    await page.getByRole(role, { name, exact: true }).click();
  }
}

export function openPage(page: Page, name: string): Promise<void> {
  return choose(page, 'link', name);
}

export function openSettings(page: Page): Promise<void> {
  return choose(page, 'button', 'Account settings');
}

/** A tab of the admin area. */
export async function openAdminTab(page: Page, name: 'People' | 'Rules' | 'Reports' | 'System'): Promise<void> {
  await openPage(page, 'Administration');
  await page.getByRole('tab', { name }).click();
}
