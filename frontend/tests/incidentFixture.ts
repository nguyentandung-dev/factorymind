import type { Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'

export async function incidentFixture(page: Page) {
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
        for (const role of ['Manager', 'Operator', 'Supervisor', 'Technician']) {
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
    return { picture, tag, secret }
}
