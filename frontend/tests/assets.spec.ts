import { navigate } from './navigation'
import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'

test('factory catalog, asset registration, relocation, status history and read-only mobile view', async ({ page }) => {
    test.setTimeout(120000)
    const password = process.env.FM_PREVIEW_PASSWORD
    if (!password) throw new Error('Synthetic preview password required')
    const tag = randomUUID().slice(0, 8)
    const secret = randomUUID() + 'Az1!'
    await page.goto('/')
    await page.evaluate(async ({ password, tag, secret }) => {
        async function post(path: string, body: unknown, token = '') {
            const response = await fetch('/api/v1/' + path, {
                method: 'POST', headers: { 'Content-Type': 'application/json', 'X-FactoryMind-Request': '1',
                    ...(token ? { Authorization: 'Bearer ' + token } : {}) },
                body: JSON.stringify(body),
            })
            if (!response.ok) throw new Error(path + ' returned ' + response.status)
            if (response.status !== 204) return response.json()
        }
        const { accessToken } = await post('auth/login', { username: 'PreviewAdmin', password })
        const create = async (path: string, body: unknown) => (await post(path, body, accessToken)).id
        const unit = (name: string, code = tag) => ({ name, code, active: true })
        const factoryId = await create('factories', unit('Assembly ' + tag))
        const areas = 'factories/' + factoryId + '/areas'
        const area = await create(areas, unit('Packaging'))
        const lines = areas + '/' + area + '/production-lines'
        await create(lines, unit('North', 'N'))
        await create(lines, unit('South', 'S'))
        for (const role of ['Manager', 'Technician']) {
            await create('users', { username: role + tag, password: secret, access: [{ role, factoryId }],
                profile: { displayName: role, email: role + tag + '@example.invalid' } })
        }
        await post('auth/logout', {})
    }, { password, tag, secret })
    await page.reload()
    const button = (name: string) => page.getByRole('button', { name, exact: true })
    const dialog = page.getByRole('dialog')
    const field = (name: string) => dialog.getByLabel(name, { exact: true })
    const choice = (name: string) => dialog.getByRole('combobox', { name, exact: true })
    async function signIn(role: string) {
        await page.getByLabel('Username').fill(role + tag)
        await page.getByLabel('Password').fill(secret)
        await button('Sign in').click()
        await navigate(page, 'Assets')
    }
    await signIn('Manager')
    for (const [tab, kind, name] of [['Types', 'type', 'Pump'], ['Manufacturers', 'manufacturer', 'Aster'], ['Models', 'model', 'P200']]) {
        await button(tab).click()
        await button('Add ' + kind).click()
        await field('Code').fill('A1')
        await field('Name').fill(name)
        if (kind === 'model') {
            await choice('Type').selectOption({ label: 'Pump · A1' })
            await choice('Manufacturer').selectOption({ label: 'Aster · A1' })
        }
        await button('Save').click()
        await expect(button('Edit ' + name)).toBeVisible()
    }
    await button('Equipment').click()
    await button('Add asset').click()
    await field('Code').fill('P-01')
    await field('Name').fill('Supply pump')
    await choice('Model').selectOption({ label: 'P200 · A1' })
    await field('Serial number').fill('SN-200')
    await choice('Criticality').selectOption('High')
    await choice('Area').selectOption({ index: 1 })
    await choice('Production line').selectOption({ label: 'North · N' })
    await button('Add attribute').click()
    await field('Attribute').fill('Power')
    await field('Value').fill('18 kW')
    await button('Save asset').click()
    await expect(dialog).toHaveCount(0)
    await page.getByLabel('Search assets').fill('sn-200')
    const pump = page.getByRole('button', { name: /Supply pump/ })
    await pump.click()
    await expect(page.getByText('18 kW')).toBeVisible()
    await button('Control station').focus()
    await page.keyboard.press('Enter')
    await expect(button('Control station')).toHaveAttribute('aria-pressed', 'true')
    await expect(page.getByText('Operator controls on the right of the drawing.')).toBeVisible()
    await expect(page.getByText('18 kW')).toBeVisible()
    await button('Edit asset').click()
    await choice('Production line').selectOption({ label: 'South · S' })
    await field('Move reason').fill('New packaging layout')
    await button('Save asset').click()
    await expect(page.getByText('New packaging layout')).toBeVisible()
    await page.setViewportSize({ width: 390, height: 844 })
    for (const status of ['Stopped', 'Maintenance', 'Retired']) {
        await button('Change status').click()
        await choice('New status').selectOption(status)
        await field('Reason').fill('Inspection ' + status)
        await button('Confirm change').click()
        await expect(page.getByText('Inspection ' + status, { exact: true })).toBeVisible()
    }
    await expect(button('Change status')).toHaveCount(0)
    await navigate(page, 'Sign out')
    await signIn('Technician')
    await page.getByLabel('Filter status').selectOption('Retired')
    await expect(pump).toBeVisible()
    await expect(button('Add asset')).toHaveCount(0)
    await pump.click()
    await expect(page.getByText('New packaging layout')).toBeVisible()
    await expect(button('Edit asset')).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await navigate(page, 'Sign out')
})
