const root = '/api/v1'
const channel = new BroadcastChannel('factorymind-session')
let access = ''
let sessionId = ''
let epoch = 0
const lock = <T>(work: () => Promise<T>) => navigator.locks.request('factorymind-refresh', work)

function reset() {
    access = sessionId = ''
    epoch++
    window.dispatchEvent(new Event('signed-out'))
}
channel.onmessage = reset

async function authenticate(action: 'refresh' | 'login', credentials?: object) {
    const start = epoch
    const response = await fetch(root + '/auth/' + action, {
        method: 'POST',
        credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json', 'X-FactoryMind-Request': '1' },
        body: credentials && JSON.stringify(credentials),
    })
    if (!response.ok) {
        if (action === 'refresh') reset()
        if (response.status === 429) throw new Error('Too many requests. Wait a moment and try again.')
        throw new Error(
            response.status === 401
                ? 'Check your username and password or try again later.'
                : 'Sign-in is unavailable.',
        )
    }
    const result = await response.json()
    if (epoch !== start || (action === 'refresh' && sessionId && sessionId !== result.sessionId)) {
        reset()
        throw new Error('Your session changed. Sign in again.')
    }
    sessionId = result.sessionId
    access = result.accessToken
    if (action === 'login') channel.postMessage('changed')
}

export function login(username: string, password: string) {
    return lock(() => authenticate('login', { username, password }))
}

export function logout() {
    return lock(async () => {
        const response = await fetch(root + '/auth/logout', {
            method: 'POST',
            headers: { 'X-FactoryMind-Request': '1' },
        })
        if (!response.ok) throw new Error('Sign-out failed. Please retry.')
        reset()
        channel.postMessage('logout')
    })
}

async function request(path: string, method: string, data?: unknown, requestKey?: string, signal?: AbortSignal) {
    const start = epoch
    const send = () =>
        fetch(root + path, {
            method,
            cache: 'no-store',
            signal,
            headers: {
                Authorization: 'Bearer ' + access, 'Content-Type': data instanceof Blob ? data.type : 'application/json',
                ...(requestKey ? { 'Idempotency-Key': requestKey } : {}),
            },
            body: data instanceof Blob ? data : JSON.stringify(data),
        })
    const previous = access
    let response = access ? await send() : undefined
    if (!response || response.status === 401) {
        await lock(async () => {
            if (epoch !== start) throw new Error('Session ended.')
            if (previous === access) await authenticate('refresh')
        })
        response = await send()
    }
    if (epoch !== start) throw new Error('Session ended.')
    if (!response.ok) {
        if (response.status === 401) reset()
        const messages: Record<number, string> = {
            400: 'Check all fields, permissions and password requirements.',
            403: 'You do not have permission for this action.',
            404: 'This item is no longer available.',
            413: 'Choose a PDF up to 10 MiB.',
            415: 'Choose a PDF file.',
            429: response.headers.has('Retry-After')
                ? 'Too many requests. Wait a moment and try again.'
                : 'Copilot request exceeds the configured budget.',
            503: 'Service temporarily unavailable. Please try again.',
            422: 'No extractable text. Scanned PDFs are unsupported.',
            409: 'Check for a duplicate, inactive parent or linked records.',
        }
        throw new Error(messages[response.status] || 'Request failed. Please try again.')
    }
    return response
}

export async function api<T>(path: string, method = 'GET', data?: unknown, requestKey?: string, signal?: AbortSignal): Promise<T> {
    const response = await request(path, method, data, requestKey, signal)
    return response.status === 204 ? (undefined as T) : response.json()
}

export async function citationPdf(path: string, page: number, signal: AbortSignal) {
    const response = await request(path, 'GET', undefined, undefined, signal)
    if (response.headers.get('Content-Type') !== 'application/pdf' || Number(response.headers.get('X-Source-Page')) !== page)
        throw new Error('Invalid source.')
    return response.blob()
}

export async function downloadPhoto(path: string, id: string) {
    return download(path + '/photos/' + id, 'photo-' + id + '.jpg')
}

export async function download(path: string, name: string) {
    const response = await request(path, 'GET')
    const link = document.createElement('a')
    link.href = URL.createObjectURL(await response.blob())
    link.download = name
    link.click()
    setTimeout(() => URL.revokeObjectURL(link.href), 30000)
}
