import { expect, test, type Page } from '@playwright/test'
import { readFileSync, writeFileSync } from 'node:fs'
import { incidentFixture } from './tests/incidentFixture'
import { manual } from './tests/manual'

const file = process.env.FM_ROLES!
type Roles = { tag: string, secret: string }

async function login(page: Page, roles: Roles, role: string, tab: string) {
    await page.getByLabel('Username').fill(role + roles.tag)
    await page.getByLabel('Password').fill(roles.secret)
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    await page.getByRole('button', { name: tab, exact: true }).click()
}

test('seed isolated press line', async ({ page }) => {
    const { tag, secret, picture } = await incidentFixture(page)
    const roles = { tag, secret }
    const click = (name: string) => page.getByRole('button', { name, exact: true }).click()
    const dialog = page.getByRole('dialog')
    const field = (name: string) => dialog.getByLabel(name, { exact: true })
    const asset = () => dialog.getByRole('combobox', { name: 'Asset', exact: true })
        .selectOption({ label: 'PR-1 · Press 1 · Press line' })
    await login(page, roles, 'Operator', 'Incidents')
    await click('Report incident')
    await asset()
    await field('Description').fill('Oil leak at cylinder')
    await page.getByLabel('Production stopped').selectOption('yes')
    await click('Submit report')
    await click('Attach photo')
    await field('Photo file').setInputFiles({
        name: 'inspection.png', mimeType: 'image/png', buffer: Buffer.from(picture, 'base64'),
    })
    await click('Upload photo')
    await expect(page.getByRole('button', { name: 'Photo 1' })).toBeVisible()
    await click('Sign out')
    await login(page, roles, 'Supervisor', 'Documents')
    await click('Upload PDF')
    await field('Title').fill('Press guide')
    await field('PDF file').setInputFiles({ name: 'guide.pdf', mimeType: 'application/pdf', buffer: manual() })
    await dialog.getByRole('checkbox', { name: /P600/ }).check()
    await click('Upload')
    await click('Review')
    await click('Confirm')
    await expect(page.getByText('v1 · Reviewed')).toBeVisible()
    await click('Work orders')
    await click('New work order')
    await asset()
    await field('Title').fill('Service drive')
    await field('Work description').fill('Replace worn bearings')
    await dialog.getByRole('combobox', { name: 'Priority' }).selectOption('High')
    await field('Due date and time').fill('2099-04-05T12:30')
    await click('Create draft')
    await click('Approve order')
    await click('Confirm approval')
    await click('Assign technician')
    await dialog.getByRole('combobox', { name: 'Technician' }).selectOption({ label: 'Technician' + tag })
    await click('Save assignment')
    await expect(dialog).toHaveCount(0)
    await click('Sign out')
    await login(page, roles, 'Manager', 'Documents')
    await click('Approve')
    await click('Confirm')
    await expect(page.getByText('v1 · Approved')).toBeVisible()
    await click('Spare parts')
    await click('New part')
    for (const [name, value] of Object.entries({
        'Part code': 'BR-42', 'Part name': 'Press bearing', 'Minimum stock': '5',
        'Unit cost': '8.75', Currency: 'USD',
    })) await field(name).fill(value)
    await dialog.getByRole('checkbox', { name: /P600/ }).check()
    await click('Save part')
    await page.getByRole('button', { name: /Press bearing/ }).click()
    await click('Adjust stock')
    await field('Quantity').fill('5')
    await field('Reason').fill('Opening count')
    await dialog.getByRole('button', { name: 'Adjust stock' }).click()
    await expect(page.getByText(/ADJUST · BR-42/)).toBeVisible()
    await click('Sign out')
    writeFileSync(file, JSON.stringify(roles), { flag: 'wx' })
})

test('verify role boundaries, assignment and offline PDF citation', async ({ page }) => {
    const roles: Roles = JSON.parse(readFileSync(file, 'utf8'))
    const button = (name: string) => page.getByRole('button', { name, exact: true })
    await page.goto('/')
    await login(page, roles, 'Operator', 'Incidents')
    await expect(button('Work orders')).toHaveCount(0)
    await page.getByRole('button', { name: /Oil leak at cylinder/ }).click()
    await expect(button('Photo 1')).toBeVisible()
    await button('Sign out').click()
    await login(page, roles, 'Technician', 'My Work')
    await expect(page.getByRole('button', { name: /Service drive/ })).toBeVisible()
    await expect(button('Accounts')).toHaveCount(0)
    await button('Documents').click()
    await expect(page.getByRole('status').filter({ hasText: 'READY' })).toBeVisible({ timeout: 30000 })
    await expect(button('Upload PDF')).toHaveCount(0)
    await button('Copilot').click()
    await expect(page.getByText(/Offline demo .* deterministic matching/)).toBeVisible()
    const conversation = page.getByRole('combobox', { name: 'Conversation' })
    const previous = await conversation.count() ? await conversation.inputValue() : ''
    await button('New chat').click()
    await page.getByRole('combobox', { name: 'Asset', exact: true }).selectOption({ label: 'PR-1 · Press 1' })
    await button('Start chat').click()
    // A restored user can still have the previous thread mounted during creation.
    await expect(conversation).toBeVisible()
    await expect(conversation).not.toHaveValue(previous)
    await page.getByLabel('Question').fill('Sample limits')
    await button('Ask').click()
    await expect(page.getByRole('log').getByText('<b>Sample limits</b>', { exact: true })).toBeVisible()
    await button('Press guide · v1 · Page 1').click()
    await expect(page.locator('dialog iframe')).toHaveAttribute('src', /^blob:.*#page=1$/)
    await button('Close').click()
    await button('Sign out').click()
    const denied = await page.evaluate(async ({ tag, secret }) => {
        const r = await fetch('/api/v1/auth/login', {
            method: 'POST', headers: { 'Content-Type': 'application/json', 'X-FactoryMind-Request': '1' },
            body: JSON.stringify({ username: 'Operator' + tag, password: secret }),
        })
        if (!r.ok) throw Error('Operator login failed')
        const headers = { Authorization: 'Bearer ' + (await r.json()).accessToken }
        const response = await fetch('/api/v1/audit', { headers })
        await fetch('/api/v1/auth/logout', { method: 'POST', headers: { 'X-FactoryMind-Request': '1' } })
        return response.status
    }, roles)
    expect(denied).toBe(403)
})
