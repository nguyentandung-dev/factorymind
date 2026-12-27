// Run only on an isolated local preview with a disposable database.
import { chromium } from '@playwright/test'

const { FM_PREVIEW_PASSWORD: admin, FM_PREVIEW_PORT: port, FM_REVIEW_USER: user, FM_REVIEW_PASSWORD: password } = process.env
if (!admin || !password || !user || !/^\d{4,5}$/.test(port ?? '')) throw Error('Synthetic preview settings required')
const browser = await chromium.launch({ channel: 'chrome' })
try {
    const page = await browser.newPage()
    const base = 'https://localhost:' + Number(port)
    await page.goto(base + '/health')
    if (page.url() !== base + '/health') throw Error('Unexpected preview origin')
    const results = await page.evaluate(async ({ admin, user, password }) => {
        let token = ''
        const send = (path, body, auth = token) => fetch('/api/v1/' + path, {
            method: body ? 'POST' : 'GET', redirect: 'error', cache: 'no-store',
            headers: {
                'X-FactoryMind-Request': '1', 'Content-Type': 'application/json',
                ...(body ? { 'Idempotency-Key': crypto.randomUUID() } : {}),
                ...(auth ? { Authorization: 'Bearer ' + auth } : {}),
            },
            body: body && JSON.stringify(body), signal: AbortSignal.timeout(15000),
        })
        async function request(path, body, auth) {
            const r = await send(path, body, auth)
            if (!r.ok) throw Error(path + ' returned ' + r.status)
            if (r.status !== 204) return r.json()
        }
        token = (await request('auth/login', { username: 'PreviewAdmin', password: admin })).accessToken
        const unit = name => ({ name, code: user, active: true })
        const factoryId = (await request('factories', unit('North assembly'))).id
        const root = 'factories/' + factoryId + '/'
        const areaId = (await request(root + 'areas', unit('Packaging'))).id
        const lineId = (await request(root + 'areas/' + areaId + '/production-lines', unit('Line 1'))).id
        const account = (username, roles) => request('users', {
            username, password, profile: { displayName: username, email: username + '@example.invalid' },
            access: roles.map(role => ({ role, factoryId })),
        })
        await account(user, ['Supervisor', 'Operator', 'Manager'])
        const technician = await account(user + 'Tech', ['Technician'])
        await request('auth/logout', {})
        const tech = (await request('auth/login', { username: user + 'Tech', password }, '')).accessToken
        token = (await request('auth/login', { username: user, password }, '')).accessToken
        const catalog = root + 'assets/catalog/'
        const typeId = (await request(catalog + 'types', unit('Drive'))).id
        const manufacturerId = (await request(catalog + 'manufacturers', unit('Example Motors'))).id
        const modelId = (await request(catalog + 'models', { ...unit('DX-3'), typeId, manufacturerId })).id
        const now = Date.now()
        const hoursAgo = n => new Date(now - n * 3600000).toISOString()
        await request(root + 'parts/rates', { hourlyRate: 24, currency: 'USD' })
        for (let i = 1; i <= 12; i++) {
            const code = 'DX-' + String(i).padStart(2, '0')
            const assetId = (await request(root + 'assets', { areaId, lineId, modelId, code, serial: user + i,
                name: 'Conveyor drive ' + i, criticality: 'High', metadata: {} })).id
            await request(root + 'parts', { code: 'BR-' + i, name: 'Drive bearing ' + i, unit: 'each',
                minimum: 5, unitCost: 8.75, currency: 'USD', modelIds: [modelId] })
            for (const description of ['Bearing noise', 'Increased vibration']) {
                await request(root + 'incidents', { assetId, description, detectedAt: hoursAgo(i), productionStopped: false })
            }
            const order = await request(root + 'work-orders', { assetId, title: 'Inspect drive ' + code,
                description: 'Measure vibration and check alignment.', priority: i % 2 ? 'High' : 'Medium', dueAt: hoursAgo(-24 * i) })
            if (i > 4) continue
            const path = root + 'work-orders/' + order.id
            async function act(action, fields, actor = token) {
                const version = (await request(path)).order.version
                await request(path + '/' + action, { version, ...fields }, actor)
            }
            await act('approve', {})
            await act('assign', { technicianId: technician.id })
            await act('start', {}, tech)
            const interval = { start: hoursAgo(2 * i), end: hoursAgo(2 * i - 1) }
            await act('labor', interval, tech)
            await act('downtime', interval, tech)
            for (const item of (await request(path)).execution.checklist)
                await act('check', { itemId: item.id, done: true }, tech)
            await act('submit', { summary: 'Aligned drive' }, tech)
            await act('accept', { outcome: 'Verified', rootCause: 'Wear' })
            await act('close', { reason: 'Inspection passed' })
        }
        const routes = ['assets', 'incidents', 'work-orders', 'parts', 'dashboard']
        const url = key => root + key + (key === 'dashboard'
            ? '?from=' + hoursAgo(48).slice(0, 10) + '&to=' + hoursAgo(-24).slice(0, 10)
            : key === 'parts' ? '' : '?page=1&size=12')
        const sample = async (key) => {
            const start = performance.now()
            let status = 0
            try {
                const response = await send(url(key))
                await response.arrayBuffer()
                status = response.status
            } catch { /* A timeout or network failure counts as an error. */ }
            return { key, ms: performance.now() - start, status }
        }
        const dashboard = await request(url('dashboard'))
        if (dashboard.workOrders !== 12 || dashboard.incidents !== 24 || dashboard.costs?.USD !== 96 ||
            dashboard.downtimeHours !== 4 || dashboard.mttrHours !== 1) throw Error('Unexpected fixture totals')
        const reports = []
        for (const concurrency of [1, 4]) {
            for (let i = 0; i < 5; i++) for (const key of routes) await request(url(key))
            const rows = []
            const begin = performance.now()
            await Promise.all(Array.from({ length: concurrency }, async (_, lane) => {
                for (let i = lane; i < 500; i += concurrency) rows.push(await sample(routes[i % routes.length]))
            }))
            const elapsed = performance.now() - begin
            for (const key of [...routes, 'mixed']) {
                const group = rows.filter(r => key === 'mixed' || r.key === key)
                const times = group.filter(r => r.status === 200).map(r => r.ms).sort((a, b) => a - b)
                const percentile = p => times[Math.ceil(times.length * p) - 1]?.toFixed(2) ?? 'N/A'
                reports.push({ concurrency, key, requests: group.length, errors: group.length - times.length,
                    p50: percentile(.5), p95: percentile(.95),
                    ...(key === 'mixed' ? { elapsedMs: elapsed.toFixed(2), requestsPerSecond: (rows.length * 1000 / elapsed).toFixed(2) } : {}) })
            }
        }
        await request('auth/logout', {})
        return reports
    }, { admin, user, password })
    console.log('Chrome', browser.version())
    for (const row of results) console.log(JSON.stringify(row))
    if (results.some(row => row.errors)) process.exitCode = 1
} finally {
    await browser.close()
}
