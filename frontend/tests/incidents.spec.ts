import { expect, test } from '@playwright/test'
import { randomUUID } from 'node:crypto'

test('mobile reporting, private photo, supervisor triage and reporter history', async ({ page }) => {
    test.setTimeout(120000)
    const password = process.env.FM_PREVIEW_PASSWORD
    if (!password) throw new Error('Synthetic preview password required')
    const tag = randomUUID().slice(0, 8)
    const secret = randomUUID() + 'Az1!'
    await page.goto('/')
    const picture = await page.evaluate(async ({ password, secret, tag }) => {
        let token = ''
        async function post(path: string, body: unknown) {
            const response = await fetch('/api/v1/' + path, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'X-FactoryMind-Request': '1',
                    ...(token ? { Authorization: 'Bearer ' + token } : {}) },
                body: JSON.stringify(body),
            })
            if (!response.ok) throw new Error(path + ' returned ' + response.status)
            if (response.status !== 204) return response.json()
        }
        token = (await post('auth/login', { username: 'PreviewAdmin', password })).accessToken
        const unit = (name: string) => ({ name, code: tag, active: true })
        const factoryId = (await post('factories', unit('Incident site ' + tag))).id
        const root = 'factories/' + factoryId
        const areaId = (await post(root + '/areas', unit('Press shop'))).id
        const lineId = (await post(root + '/areas/' + areaId + '/production-lines', unit('Press line'))).id
        for (const role of ['Manager', 'Operator', 'Supervisor']) {
            await post('users', { username: role + tag, password: secret, access: [{ factoryId, role }],
                profile: { displayName: role, email: role + tag + '@example.invalid' } })
        }
        await post('auth/logout', {})
        token = ''
        token = (await post('auth/login', { username: 'Manager' + tag, password: secret })).accessToken
        const catalog = root + '/assets/catalog/'
        const typeId = (await post(catalog + 'types', unit('Press'))).id
        const manufacturerId = (await post(catalog + 'manufacturers', unit('Precision'))).id
        const modelId = (await post(catalog + 'models', { ...unit('P600'), typeId, manufacturerId })).id
        await post(root + '/assets', { areaId, lineId, modelId, code: 'PR-1', serial: tag,
            name: 'Press 1', criticality: 'High', metadata: {} })
        await post('auth/logout', {})
        const canvas = document.createElement('canvas')
        const ctx = canvas.getContext('2d')!
        ctx.fillStyle = '#21665c'
        ctx.fillRect(0, 0, 160, 120)
        return canvas.toDataURL('image/png').split(',')[1]
    }, { password, secret, tag })
    await page.reload()
    const button = (name: string) => page.getByRole('button', { name, exact: true })
    const choice = (name: string) => page.getByRole('combobox', { name, exact: true })
    async function login(role: string) {
        await page.getByLabel('Username').fill(role + tag)
        await page.getByLabel('Password').fill(secret)
        await button('Sign in').click()
        await button('Incidents').click()
    }
    const mobileFits = async () => expect(await page.evaluate(() =>
        document.documentElement.scrollWidth <= innerWidth &&
        [...document.querySelectorAll('dialog')].every(d => d.scrollWidth <= d.clientWidth))).toBe(true)
    await page.setViewportSize({ width: 390, height: 844 })
    await login('Operator')
    await button('Report incident').click()
    await choice('Asset').selectOption({ label: 'PR-1 · Press 1 · Press line' })
    await page.getByLabel('Description').fill('Oil leak at cylinder')
    await choice('Production stopped').selectOption('yes')
    await mobileFits()
    await button('Submit report').click()
    const code = await page.getByText(/^INC-[A-F0-9]{32}$/).innerText()
    await expect(button('Triage')).toHaveCount(0)
    await button('Attach photo').click()
    await page.getByLabel('Photo file').setInputFiles({
        name: 'inspection.png', mimeType: 'image/png', buffer: Buffer.from(picture, 'base64'),
    })
    await button('Upload photo').click()
    await expect(button('Photo 1')).toBeVisible()
    await mobileFits()
    await button('Sign out').click()
    await page.setViewportSize({ width: 1366, height: 900 })
    await login('Supervisor')
    await expect(button('Report incident')).toHaveCount(0)
    const row = page.getByRole('button', { name: /Oil leak at cylinder/ })
    await row.click()
    await expect(page.getByText(code, { exact: true })).toBeVisible()
    const pending = page.waitForEvent('download')
    await button('Photo 1').click()
    const download = await pending
    expect(download.suggestedFilename()).toMatch(/^photo-[a-f0-9-]+\.jpg$/)
    expect(await download.failure()).toBeNull()
    await button('Triage').click()
    await choice('Category').selectOption('Mechanical')
    await choice('Priority').selectOption('High')
    await page.getByLabel('Triage notes').fill('Inspect seal before restart')
    await page.getByLabel('SLA target').fill('2099-10-04T12:30')
    await button('Save triage').click()
    await expect(page.getByText('REPORTED → TRIAGED')).toBeVisible()
    await button('Sign out').click()
    await login('Operator')
    await choice('Incident status').selectOption('TRIAGED')
    await row.click()
    await expect(page.getByText('REPORTED → TRIAGED')).toBeVisible()
    await expect(button('Attach photo')).toHaveCount(0)
    await expect(button('Reject')).toHaveCount(0)
    await button('Sign out').click()
})
