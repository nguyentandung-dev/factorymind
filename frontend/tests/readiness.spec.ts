import { navigate } from './navigation'
import { expect, test } from '@playwright/test'
import { incidentFixture } from './incidentFixture'

test('operator permissions, mobile keyboard navigation and dialog focus', async ({ page }) => {
    test.setTimeout(90000)
    const { tag, secret } = await incidentFixture(page)
    const username = 'Operator' + tag
    const denials = await page.evaluate(async ({ username, secret }) => {
        const auth = await fetch('/api/v1/auth/login', {
            method: 'POST', headers: { 'Content-Type': 'application/json', 'X-FactoryMind-Request': '1' },
            body: JSON.stringify({ username, password: secret }),
        })
        if (!auth.ok) throw Error('Fixture sign-in failed')
        const headers = { Authorization: 'Bearer ' + (await auth.json()).accessToken }
        const get = (path: string) => fetch('/api/v1/' + path, { headers })
        const [factory] = await (await get('access/factories')).json()
        const root = 'factories/' + factory.id
        const codes = await Promise.all(['users', 'audit', root + '/work-orders',
            root + '/dashboard?from=2026-01-01&to=2026-01-31'].map(async path => (await get(path)).status))
        const logout = await fetch('/api/v1/auth/logout', { method: 'POST', headers: { 'X-FactoryMind-Request': '1' } })
        if (!logout.ok) throw Error('Fixture sign-out failed')
        return codes
    }, { username, secret })
    expect(denials).toEqual([403, 403, 403, 403])

    const button = (name: string) => page.getByRole('button', { name, exact: true })
    await page.setViewportSize({ width: 320, height: 800 })
    await page.getByLabel('Username').fill(username)
    await page.getByLabel('Password').fill(secret)
    await button('Sign in').click()
    await expect(page.getByRole('heading', { name: 'My profile' })).toBeVisible()
    await button('Open navigation').press('Enter')
    await page.keyboard.press('Escape')
    await expect(button('Open navigation')).toBeFocused()
    await button('Open navigation').press('Enter')
    for (const name of ['Accounts', 'Audit history', 'Work orders', 'Dashboard', 'Maintenance'])
        await expect(button(name)).toHaveCount(0)
    await button('Incidents').focus()
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: 'Incidents', exact: true })).toBeFocused()
    await expect(page.getByText('No matching incidents.')).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await button('Report incident').focus()
    await page.keyboard.press('Enter')
    await expect(page.getByRole('dialog')).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(button('Report incident')).toBeFocused()
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await navigate(page, 'Copilot')
    await expect(page.getByText(/Offline demo .* deterministic matching/)).toBeVisible()
    await expect(page.getByText(/Start a chat to look up/)).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await navigate(page, 'Sign out')
})
