import { navigate } from './navigation'
import { expect, test, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'

async function signIn(page: Page, username: string, password: string) {
    await page.goto('/')
    await page.getByLabel('Username').fill(username)
    await page.getByLabel('Password').fill(password)
    await page.getByRole('button', { name: 'Sign in' }).click()
}

async function fits(page: Page) {
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)
}

test('trusted login, two tabs, directory, scoped organization, profile and sign out', async ({
    page,
    context,
}) => {
    test.setTimeout(120000)
    const password = process.env.FM_PREVIEW_PASSWORD
    if (!password) throw new Error('Set the synthetic preview password for the disposable database.')
    const suffix = randomUUID().slice(0, 6)
    const username = 'operator' + suffix
    const generated = randomUUID() + 'Az3!'
    const account = 'Taylor ' + suffix
    const factory = 'Workshop ' + suffix
    const button = (name: string) => page.getByRole('button', { name, exact: true })
    await page.setViewportSize({ width: 1440, height: 900 })
    await signIn(page, 'PreviewAdmin', password)
    await expect(button('Add account')).toBeVisible()
    await fits(page)
    const second = await context.newPage()
    await Promise.all([second.goto('/'), page.reload()])
    await expect(second.getByRole('button', { name: 'Add account' })).toBeVisible()
    await expect(button('Add account')).toBeVisible()
    expect(
        (await context.cookies()).some(
            (c) => c.name.startsWith('__Host-') && c.httpOnly && c.secure && c.sameSite === 'Strict',
        ),
    ).toBe(true)
    expect(await page.evaluate(() => localStorage.length + sessionStorage.length)).toBe(0)
    await navigate(page, 'Organization')
    await button('Add factory').click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Name').fill(factory)
    await dialog.getByLabel('Code').fill('P' + suffix)
    await button('Create').click()
    // A preserved preview can have more than one page of synthetic factories.
    await expect(dialog).toHaveCount(0)
    await page.getByLabel('Search', { exact: true }).fill(factory)
    await button(factory).click()
    await button('Add area').click()
    await dialog.getByLabel('Name').fill('Finishing')
    await dialog.getByLabel('Code').fill('FIN')
    await button('Create').click()
    await button('Finishing').click()
    await button('Add production line').click()
    await dialog.getByLabel('Name').fill('Line 1')
    await dialog.getByLabel('Code').fill('L1')
    await button('Create').click()
    await expect(page.getByText('Line 1', { exact: true })).toBeVisible()
    await navigate(page, 'Accounts')
    await button('Add account').click()
    await dialog.getByLabel('Username').fill(username)
    await dialog.getByLabel('Display name').fill(account)
    await dialog.getByLabel('Email').fill(username + '@example.invalid')
    await dialog.getByLabel('Initial password').fill(generated)
    await dialog.getByLabel('Factory').selectOption({ label: factory })
    await button('Create account').click()
    await expect(dialog).toHaveCount(0)
    await page.getByLabel('Search').fill(username)
    await expect(button('Edit ' + account)).toBeVisible()
    await page.setViewportSize({ width: 390, height: 844 })
    await fits(page)
    await button('Edit ' + account).click()
    await dialog.getByLabel('Role').selectOption('Manager')
    await fits(page)
    await button('Save access').click()
    await expect(page.getByText('Manager · ' + factory)).toBeVisible()
    await navigate(page, 'Sign out')
    await expect(second.getByLabel('Username')).toBeVisible()
    await fits(page)
    await signIn(page, username, generated)
    await expect(page.getByRole('heading', { name: 'My profile' })).toBeVisible()
    await expect(button('Accounts')).toHaveCount(0)
    await page.getByLabel('Display name').fill('Taylor Morgan')
    await button('Save profile').click()
    await expect(page.getByRole('status')).toBeVisible()
    await navigate(page, 'Organization')
    await expect(button(factory)).toBeVisible()
    await expect(button('Add factory')).toHaveCount(0)
    await expect(page.getByText('Riverside Works')).toHaveCount(0)
    await fits(page)
    await navigate(page, 'Sign out')
    await expect(page.getByLabel('Username')).toBeVisible()
    await signIn(page, 'PreviewAdmin', password)
    await page.getByLabel('Search').fill(username)
    await button('Disable Taylor Morgan').click()
    await button('Disable account').click()
    await expect(page.getByText('Disabled', { exact: true })).toBeVisible()
    await navigate(page, 'Sign out')
    await expect(page.getByLabel('Username')).toBeVisible()
})
