import type { Page } from '@playwright/test'

export async function navigate(page: Page, name: string) {
    await page.locator('#workspace').waitFor()
    if (await page.getByRole('button', { name: 'Open navigation' }).isVisible())
        await page.getByRole('button', { name: 'Open navigation' }).click()
    await page.locator('aside').getByRole('button', { name, exact: true }).click()
}
